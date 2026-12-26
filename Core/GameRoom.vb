Imports System.Net
Imports System.Net.Sockets
Imports System.Security.Cryptography.X509Certificates
Imports System.Threading

''' <summary>
''' A game room running on the hosting player's computer. Guests connect to it directly.
''' Events are raised on background threads.
''' </summary>
Public NotInheritable Class RoomHost
    Private Class Guest
        Public Conn As Connection
        Public Name As String
    End Class

    Friend Shared ReadOnly PasswordTime As TimeSpan = TimeSpan.FromMinutes(2)

    Private ReadOnly _lock As New Object()
    Private ReadOnly _guests As New List(Of Guest)
    Private ReadOnly _tickets As New Dictionary(Of String, String)
    Private ReadOnly _hostName As String
    Private ReadOnly _maxPlayers As Integer
    Private ReadOnly _certificate As X509Certificate2
    Private _listener As TcpListener
    Private _timer As Timer
    Private _pending As Integer

    ''' <summary>Empty means the room is open to everyone.</summary>
    Public Property Password As String = ""

    Public Event MembersChanged(names As List(Of String))
    Public Event ChatReceived(name As String, text As String)

    Public Sub New(hostName As String, maxPlayers As Integer)
        _hostName = hostName
        _maxPlayers = maxPlayers
        _certificate = Tls.CreateCertificate("Errant Venture game room")
    End Sub

    Public ReadOnly Property Fingerprint As String
        Get
            Return Tls.Fingerprint(_certificate)
        End Get
    End Property

    Public ReadOnly Property Port As Integer
        Get
            Return DirectCast(_listener.LocalEndpoint, IPEndPoint).Port
        End Get
    End Property

    Public Sub Start(port As Integer)
        _listener = New TcpListener(IPAddress.Any, port)
        _listener.ExclusiveAddressUse = True
        _listener.Start()
        _timer = New Timer(AddressOf SendPings, Nothing, 5000, 5000)
        Dim ignored = AcceptLoopAsync(_listener)
    End Sub

    ''' <summary>Called when the lobby server announces that a player is on the way.</summary>
    Public Sub ExpectGuest(name As String, ticket As String)
        If name Is Nothing OrElse ticket Is Nothing Then Return
        SyncLock _lock
            If _tickets.Count > 200 Then _tickets.Clear()
            _tickets(ticket) = name
        End SyncLock
    End Sub

    Public Function MemberNames() As List(Of String)
        SyncLock _lock
            Return Names()
        End SyncLock
    End Function

    Private Function Names() As List(Of String)
        Dim result As New List(Of String) From {_hostName}
        result.AddRange(_guests.Select(Function(g) g.Name))
        Return result
    End Function

    Private Async Function AcceptLoopAsync(listener As TcpListener) As Task
        Do
            Dim client As TcpClient
            Try
                client = Await listener.AcceptTcpClientAsync().ConfigureAwait(False)
            Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is InvalidOperationException
                Return
            Catch ex As SocketException
                If ex.SocketErrorCode = SocketError.OperationAborted OrElse ex.SocketErrorCode = SocketError.Interrupted Then Return
                Continue Do
            End Try
            If Volatile.Read(_pending) >= 20 Then
                client.Dispose()
            Else
                Dim ignored = HandleGuestAsync(client)
            End If
        Loop
    End Function

    Private Async Function HandleGuestAsync(client As TcpClient) As Task
        Dim guest As New Guest()
        Interlocked.Increment(_pending)
        Try
            Dim stream = Await Tls.AcceptAsync(client, _certificate).ConfigureAwait(False)
            guest.Conn = New Connection(client, stream, 16 * 1024)
            Await guest.Conn.RunAsync(Function(m) HandleAsync(guest, m)).ConfigureAwait(False)
        Catch ex As Exception
            client.Dispose()
        End Try
        Interlocked.Decrement(_pending)

        Dim removed As Boolean
        SyncLock _lock
            removed = _guests.Remove(guest)
        End SyncLock
        If removed Then AnnounceMembers()
    End Function

    Private Async Function HandleAsync(guest As Guest, m As Message) As Task
        If guest.Name Is Nothing Then
            If m.Type = MsgType.RoomHello Then Await AdmitAsync(guest, m).ConfigureAwait(False)
        ElseIf m.Type = MsgType.Chat Then
            Dim text = Rules.CleanText(m.Text, Rules.MaxChatLength)
            If text.Length = 0 Then Return
            BroadcastToGuests(New Message(MsgType.Chat) With {.Name = guest.Name, .Text = text})
            RaiseEvent ChatReceived(guest.Name, text)
        End If
    End Function

    Private Async Function AdmitAsync(guest As Guest, m As Message) As Task
        ' The guest can get here a moment before the server's announcement does.
        Dim name As String = Nothing
        For attempt = 1 To 50
            SyncLock _lock
                If m.Ticket IsNot Nothing Then _tickets.TryGetValue(m.Ticket, name)
            End SyncLock
            If name IsNot Nothing Then Exit For
            Await Task.Delay(100).ConfigureAwait(False)
        Next
        If name Is Nothing Then
            Refuse(guest, "The host could not confirm who you are.")
            Return
        End If

        Dim required = Password
        If Not String.IsNullOrEmpty(required) AndAlso m.Password <> required Then
            If String.IsNullOrEmpty(m.Password) Then
                ' Give the player time to type it; pings only start once they are in.
                guest.Conn.IdleTimeout = PasswordTime
                guest.Conn.Send(New Message(MsgType.RoomPasswordNeeded))
            Else
                Refuse(guest, "Incorrect password.")
            End If
            Return
        End If

        Dim replaced As Guest
        Dim full As Boolean
        SyncLock _lock
            _tickets.Remove(m.Ticket)
            replaced = _guests.FirstOrDefault(Function(g) g.Name = name)
            If replaced IsNot Nothing Then _guests.Remove(replaced)
            full = _guests.Count + 1 >= _maxPlayers
            If Not full Then
                guest.Conn.IdleTimeout = TimeSpan.FromSeconds(30)
                guest.Name = name
                _guests.Add(guest)
            End If
        End SyncLock
        replaced?.Conn.Close()
        If full Then
            Refuse(guest, "That room is full.")
        Else
            AnnounceMembers()
        End If
    End Function

    Private Shared Sub Refuse(guest As Guest, reason As String)
        guest.Conn.Send(New Message(MsgType.RoomRefused) With {.Text = reason})
        guest.Conn.CloseAfterSending()
    End Sub

    Private Sub AnnounceMembers()
        Dim current = MemberNames()
        BroadcastToGuests(New Message(MsgType.RoomMembers) With {.Names = current})
        RaiseEvent MembersChanged(current)
    End Sub

    Public Sub SendChat(text As String)
        text = Rules.CleanText(text, Rules.MaxChatLength)
        If text.Length = 0 Then Return
        BroadcastToGuests(New Message(MsgType.Chat) With {.Name = _hostName, .Text = text})
        RaiseEvent ChatReceived(_hostName, text)
    End Sub

    Public Sub LaunchGame(game As String)
        BroadcastToGuests(New Message(MsgType.RoomLaunch) With {.Game = game})
    End Sub

    Public Sub RemoveGuest(name As String)
        Dim found As Guest
        SyncLock _lock
            found = _guests.FirstOrDefault(Function(g) g.Name = name)
        End SyncLock
        If found IsNot Nothing Then Refuse(found, "The host has removed you from the game room.")
    End Sub

    Public Sub Close()
        _timer?.Dispose()
        _listener?.Stop()
        Dim all As List(Of Guest)
        SyncLock _lock
            all = _guests.ToList()
        End SyncLock
        For Each g In all
            g.Conn.Send(New Message(MsgType.RoomClosed))
            g.Conn.CloseAfterSending()
        Next
    End Sub

    Private Sub SendPings(state As Object)
        BroadcastToGuests(New Message(MsgType.Ping))
    End Sub

    Private Sub BroadcastToGuests(m As Message)
        Dim payload = m.ToBytes()
        SyncLock _lock
            For Each g In _guests
                g.Conn.SendRaw(payload)
            Next
        End SyncLock
    End Sub
End Class

''' <summary>A guest's connection to someone else's game room. Events are raised on background threads.</summary>
Public NotInheritable Class RoomGuest
    Private _connection As Connection
    Private _ticket As String

    Private _address As String = ""

    Public ReadOnly Property HostAddress As String
        Get
            Return _address
        End Get
    End Property

    Public Event MembersChanged(names As List(Of String))
    Public Event ChatReceived(name As String, text As String)
    Public Event LaunchRequested(game As String)
    Public Event PasswordNeeded()
    ''' <summary>Raised once when the connection ends, with a reason that can be shown to the player.</summary>
    Public Event Ended(reason As String)

    ''' <param name="directions">The RoomAddress message from the lobby server.</param>
    Public Async Function JoinAsync(directions As Message) As Task
        If Not Rules.IsSafeAddress(directions.Address) OrElse Not Rules.IsValidPort(directions.Port) Then
            Throw New InvalidOperationException("The server gave an address that is not valid.")
        End If
        _address = directions.Address
        _ticket = directions.Ticket
        Dim result = Await Tls.ConnectAsync(directions.Address, directions.Port)
        If Not String.Equals(result.Fingerprint, directions.Fingerprint, StringComparison.OrdinalIgnoreCase) Then
            result.Client.Dispose()
            Throw New InvalidOperationException("The computer that answered is not the one hosting this game.")
        End If
        _connection = New Connection(result.Client, result.Stream, 64 * 1024)
        Dim ignored = RunAsync(_connection)
        SendPassword(Nothing)
    End Function

    Public Sub SendPassword(password As String)
        _connection.Send(New Message(MsgType.RoomHello) With {.Ticket = _ticket, .Password = password})
    End Sub

    Public Sub SendChat(text As String)
        text = Rules.CleanText(text, Rules.MaxChatLength)
        If text.Length > 0 Then _connection?.Send(New Message(MsgType.Chat) With {.Text = text})
    End Sub

    Public Sub Leave()
        _connection?.CloseAfterSending()
    End Sub

    Private Async Function RunAsync(connection As Connection) As Task
        Dim reason = "The connection to the host has been lost."
        Await connection.RunAsync(
            Function(m)
                Select Case m.Type
                    Case MsgType.Ping : connection.Send(New Message(MsgType.Pong))
                    Case MsgType.RoomMembers
                        connection.IdleTimeout = TimeSpan.FromSeconds(30)
                        RaiseEvent MembersChanged(If(m.Names, New List(Of String)))
                    Case MsgType.Chat : RaiseEvent ChatReceived(m.Name, m.Text)
                    Case MsgType.RoomLaunch : RaiseEvent LaunchRequested(m.Game)
                    Case MsgType.RoomPasswordNeeded
                        connection.IdleTimeout = RoomHost.PasswordTime
                        RaiseEvent PasswordNeeded()
                    Case MsgType.RoomRefused : reason = m.Text
                    Case MsgType.RoomClosed : reason = "The host has closed the game room."
                End Select
                Return Task.CompletedTask
            End Function).ConfigureAwait(False)
        RaiseEvent Ended(reason)
    End Function
End Class
