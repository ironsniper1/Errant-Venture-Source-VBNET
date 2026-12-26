Imports System.Net
Imports System.Net.Sockets
Imports System.Security.Cryptography
Imports System.Security.Cryptography.X509Certificates
Imports System.Threading

''' <summary>
''' The lobby server, without any user interface. The server decides who may do what: it uses the
''' account a connection logged in with and never a name or rank the client claims to have.
''' </summary>
Public NotInheritable Class LobbyServer
    Private Const MaxClientMessage = 16 * 1024
    Private Const MaxConnections = 500
    Private Const MaxPerAddress = 64
    Private Const MaxFailuresPerAddress = 20
    Private Const MaxRegistrationsPerAddress = 20

    Private Class Session
        Public Conn As Connection
        Public Address As String
        Public OverrideAddress As String
        Public InstallId As String
        Public SaidHello As Boolean
        Public Name As String
        Public Role As Role
        Public Status As String = PlayerStatus.Lurking
        Public Latency As Integer = -1
        Public PingSentAt As Long
        Public Failures As Integer
        Public ChatTokens As Double = 10
        Public ChatRefilledAt As Long = Environment.TickCount64
        Public Room As Room

        Public ReadOnly Property PublicAddress As String
            Get
                Return If(String.IsNullOrEmpty(OverrideAddress), Address, OverrideAddress)
            End Get
        End Property
    End Class

    Private Class Room
        Public Info As RoomInfo
        Public Port As Integer
        Public Fingerprint As String
        Public Owner As Session
    End Class

    Private ReadOnly _store As DataStore
    Private ReadOnly _lock As New Object()
    Private ReadOnly _sessions As New List(Of Session)
    Private ReadOnly _rooms As New List(Of Room)
    Private ReadOnly _loginFailures As New Dictionary(Of String, Integer)
    Private ReadOnly _registrations As New Dictionary(Of String, Integer)
    Private ReadOnly _hashGate As New SemaphoreSlim(Math.Max(1, Environment.ProcessorCount \ 2))
    Private _nextRoomId As Integer = 1
    Private _listener As TcpListener
    Private _certificate As X509Certificate2
    Private _timer As Timer
    Private _ticks As Integer

    ''' <summary>A line for the server log. Passwords and private pages are never included.</summary>
    Public Event Logged(line As String)
    ''' <summary>Players or rooms changed. Raised on a background thread.</summary>
    Public Event StateChanged()

    Public Sub New(store As DataStore)
        _store = store
    End Sub

    Public ReadOnly Property Fingerprint As String
        Get
            Return If(_certificate Is Nothing, "", Tls.Fingerprint(_certificate))
        End Get
    End Property

    Public ReadOnly Property Port As Integer
        Get
            Return DirectCast(_listener.LocalEndpoint, IPEndPoint).Port
        End Get
    End Property

    Public Sub Start(port As Integer)
        _certificate = Tls.LoadOrCreateCertificate(_store.PathOf("server.pfx"), "Errant Venture server")
        _listener = New TcpListener(IPAddress.Any, port)
        _listener.ExclusiveAddressUse = True
        _listener.Start()
        _timer = New Timer(AddressOf OnTimer, Nothing, 5000, 5000)
        Log($"Listening on port {Me.Port}")
        Dim ignored = AcceptLoopAsync(_listener)
    End Sub

    Public Sub [Stop]()
        _timer?.Dispose()
        _listener?.Stop()
        Dim open As List(Of Session)
        SyncLock _lock
            open = _sessions.ToList()
        End SyncLock
        For Each s In open
            s.Conn.Close()
        Next
    End Sub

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
            Dim ignored = HandleClientAsync(client)
        Loop
    End Function

    Private Async Function HandleClientAsync(client As TcpClient) As Task
        Dim session As Session = Nothing
        Try
            Dim address = DirectCast(client.Client.RemoteEndPoint, IPEndPoint).Address.ToString()
            SyncLock _lock
                If _sessions.Count >= MaxConnections OrElse
                   _sessions.Where(Function(s) s.Address = address).Count() >= MaxPerAddress Then
                    client.Dispose()
                    Return
                End If
            End SyncLock

            Dim stream = Await Tls.AcceptAsync(client, _certificate).ConfigureAwait(False)
            Dim current As New Session With {
                .Conn = New Connection(client, stream, MaxClientMessage), .Address = address}
            session = current
            SyncLock _lock
                _sessions.Add(current)
            End SyncLock
            Await current.Conn.RunAsync(Function(m) HandleAsync(current, m)).ConfigureAwait(False)
        Catch ex As Exception
            ' Port scanners and dropped handshakes land here; one bad client must not affect the rest.
            client.Dispose()
        End Try
        If session IsNot Nothing Then Remove(session)
    End Function

    Private Sub Remove(s As Session)
        Dim name As String
        SyncLock _lock
            _sessions.Remove(s)
            name = s.Name
            If name IsNot Nothing Then SignOut(s)
        End SyncLock
        If name IsNot Nothing Then Log(name & " leaves")
        RaiseEvent StateChanged()
    End Sub

    ''' <summary>Must be called inside the lock.</summary>
    Private Sub SignOut(s As Session)
        Dim name = s.Name
        If name Is Nothing Then Return
        s.Name = Nothing
        CloseRoom(s)
        Broadcast(New Message(MsgType.Left) With {.Name = name})
        BroadcastPlayers()
    End Sub

    ' --- Incoming messages ---

    Private Async Function HandleAsync(s As Session, m As Message) As Task
        Try
            Select Case m.Type
                Case MsgType.Hello : HandleHello(s, m)
                Case MsgType.Pong : HandlePong(s)
                Case MsgType.Login : Await HandleLoginAsync(s, m).ConfigureAwait(False)
                Case MsgType.Register : Await HandleRegisterAsync(s, m).ConfigureAwait(False)
                Case Else
                    SyncLock _lock
                        If s.Name IsNot Nothing Then HandleSignedIn(s, m)
                    End SyncLock
            End Select
        Catch ex As Exception
            Log($"Error handling '{Rules.CleanText(m.Type, 20)}': {ex.GetType().Name}: {ex.Message}")
        End Try
    End Function

    Private Sub HandleHello(s As Session, m As Message)
        If s.SaidHello Then Return
        s.SaidHello = True
        s.InstallId = Rules.CleanText(m.InstallId, 64)
        If Rules.IsSafeAddress(m.Address) Then s.OverrideAddress = m.Address
        s.Conn.Send(New Message(MsgType.Welcome) With {
            .Version = Rules.AppVersion, .Address = s.PublicAddress, .Names = _store.FilterWords()})
    End Sub

    Private Sub HandlePong(s As Session)
        SyncLock _lock
            If s.PingSentAt > 0 Then
                s.Latency = CInt(Math.Min(9999, Environment.TickCount64 - s.PingSentAt))
                s.PingSentAt = 0
            End If
        End SyncLock
    End Sub

    Private Async Function HandleLoginAsync(s As Session, m As Message) As Task
        If Not s.SaidHello OrElse s.Name IsNot Nothing Then Return

        SyncLock _lock
            Dim failures As Integer
            _loginFailures.TryGetValue(s.Address, failures)
            If failures >= MaxFailuresPerAddress OrElse s.Failures >= 5 Then
                Refuse(s, MsgType.LoginFailed, "Too many failed logins. Try again in a few minutes.")
                s.Conn.CloseAfterSending()
                Return
            End If
        End SyncLock

        Dim account = _store.FindAccount(m.Name)
        Dim password = If(m.Password, "")
        Dim ok = False
        If password.Length <= Rules.MaxPasswordLength Then
            Await _hashGate.WaitAsync().ConfigureAwait(False)
            Try
                ' Unknown names cost the same time as known ones, so timing does not reveal who exists.
                Dim hash = If(account Is Nothing, DummyHash.Value, account.Password)
                ok = Await Task.Run(Function() hash.Matches(password)).ConfigureAwait(False) AndAlso account IsNot Nothing
            Finally
                _hashGate.Release()
            End Try
        End If

        If Not ok Then
            SyncLock _lock
                Dim failures As Integer
                _loginFailures.TryGetValue(s.Address, failures)
                _loginFailures(s.Address) = failures + 1
                s.Failures += 1
            End SyncLock
            Refuse(s, MsgType.LoginFailed, "That user ID and password were not recognised.")
            Return
        End If

        Dim ban = _store.FindBan(account.Name, s.InstallId)
        If ban IsNot Nothing Then
            Refuse(s, MsgType.LoginFailed, "You are banned from this server. Reason: " & ban.Reason)
            Log(account.Name & " tried to log in but is banned")
            Return
        End If

        SyncLock _lock
            If s.Conn.IsClosed Then Return
            Dim older = FindOnline(account.Name)
            If older IsNot Nothing Then
                older.Conn.Send(New Message(MsgType.Kicked) With {.Text = "You have logged in somewhere else."})
                SignOut(older)
                older.Conn.CloseAfterSending()
            End If
            s.Name = account.Name
            s.Role = Rules.ParseRole(account.Role)
            s.Status = PlayerStatus.Lurking
            s.Conn.Send(New Message(MsgType.LoggedIn) With {.Name = s.Name, .Role = s.Role.ToString()})
            BroadcastPlayers()
            s.Conn.Send(RoomsMessage())
            Broadcast(New Message(MsgType.Joined) With {.Name = s.Name})
        End SyncLock
        Log(account.Name & " enters")
        RaiseEvent StateChanged()
    End Function

    Private Shared ReadOnly DummyHash As New Lazy(Of PasswordHash)(Function() PasswordHash.Create("not a real password"))

    Private Async Function HandleRegisterAsync(s As Session, m As Message) As Task
        If Not s.SaidHello OrElse s.Name IsNot Nothing Then Return
        Dim problem = If(Rules.CheckNewName(m.Name), Rules.CheckNewPassword(m.Password))
        If problem Is Nothing AndAlso _store.FindBan(m.Name, s.InstallId) IsNot Nothing Then problem = "You are banned from this server."
        If problem Is Nothing AndAlso _store.FindAccount(m.Name) IsNot Nothing Then problem = "That user already exists. Try another."
        If problem Is Nothing Then
            SyncLock _lock
                Dim count As Integer
                _registrations.TryGetValue(s.Address, count)
                If count >= MaxRegistrationsPerAddress Then
                    problem = "Too many registrations from your address. Try again later."
                Else
                    _registrations(s.Address) = count + 1
                End If
            End SyncLock
        End If
        If problem IsNot Nothing Then
            Refuse(s, MsgType.RegisterFailed, problem)
            Return
        End If

        Dim hash As PasswordHash
        Await _hashGate.WaitAsync().ConfigureAwait(False)
        Try
            hash = Await Task.Run(Function() PasswordHash.Create(m.Password)).ConfigureAwait(False)
        Finally
            _hashGate.Release()
        End Try
        If _store.AddAccount(m.Name, hash) Then
            s.Conn.Send(New Message(MsgType.Registered) With {.Name = m.Name})
            Log(m.Name & " registered")
            RaiseEvent StateChanged()
        Else
            Refuse(s, MsgType.RegisterFailed, "That user already exists. Try another.")
        End If
    End Function

    Private Shared Sub Refuse(s As Session, type As String, reason As String)
        s.Conn.Send(New Message(type) With {.Text = reason})
    End Sub

    ''' <summary>Messages that need a logged-in player. Runs inside the lock.</summary>
    Private Sub HandleSignedIn(s As Session, m As Message)
        Select Case m.Type
            Case MsgType.Chat
                Dim text = Rules.CleanText(m.Text, Rules.MaxChatLength)
                If text.Length = 0 OrElse Not MaySpeak(s) Then Return
                Broadcast(New Message(MsgType.Chat) With {.Name = s.Name, .Text = text})
                Log($"{s.Name}: {text}")

            Case MsgType.Page
                Dim text = Rules.CleanText(m.Text, Rules.MaxChatLength)
                If text.Length = 0 OrElse Not MaySpeak(s) Then Return
                Dim target = FindOnline(m.Target)
                If target Is Nothing Then
                    Notice(s, "That player is no longer online.")
                ElseIf target.Status = PlayerStatus.Playing Then
                    Notice(s, target.Name & " is in a game and can't be paged right now. Please try again later.")
                Else
                    target.Conn.Send(New Message(MsgType.Page) With {.Name = s.Name, .Target = target.Name, .Text = text})
                    s.Conn.Send(New Message(MsgType.Page) With {.Name = s.Name, .Target = target.Name, .Text = text})
                End If

            Case MsgType.SetStatus
                If Not PlayerStatus.IsValid(m.Status) OrElse m.Status = s.Status Then Return
                s.Status = m.Status
                BroadcastPlayers()

            Case MsgType.RoomOpen : OpenRoom(s, m)
            Case MsgType.RoomUpdate : UpdateRoom(s, m)
            Case MsgType.RoomClose : CloseRoom(s)
            Case MsgType.RoomJoin : JoinRoom(s, m)

            Case MsgType.Kick, MsgType.Ban, MsgType.Unban, MsgType.BanList, MsgType.SetRole
                Moderate(s, m)
        End Select
    End Sub

    ''' <summary>Allows bursts of ten messages, then two a second.</summary>
    Private Shared Function MaySpeak(s As Session) As Boolean
        Dim now = Environment.TickCount64
        s.ChatTokens = Math.Min(10, s.ChatTokens + (now - s.ChatRefilledAt) / 500.0)
        s.ChatRefilledAt = now
        If s.ChatTokens < 1 Then
            Notice(s, "You are sending messages too quickly.")
            Return False
        End If
        s.ChatTokens -= 1
        Return True
    End Function

    ' --- Game rooms (all inside the lock) ---

    Private Sub OpenRoom(s As Session, m As Message)
        Dim title = Rules.CleanText(m.Title, Rules.MaxTitleLength)
        Dim problem As String = Nothing
        If title.Length = 0 Then
            problem = "Enter a game name."
        ElseIf s.Room IsNot Nothing Then
            problem = "You are already hosting a game."
        ElseIf _rooms.Any(Function(r) String.Equals(r.Info.Title, title, StringComparison.OrdinalIgnoreCase)) Then
            problem = "That game name already exists."
        ElseIf Not GameCode.IsValid(m.Game) OrElse Not Rules.IsValidPort(m.Port) OrElse
               m.MaxPlayers < 2 OrElse m.MaxPlayers > Rules.MaxRoomPlayers OrElse
               m.Fingerprint Is Nothing OrElse m.Fingerprint.Length <> 64 Then
            problem = "Those game settings are not valid."
        End If
        If problem IsNot Nothing Then
            Refuse(s, MsgType.RoomRefused, problem)
            Return
        End If

        Dim room As New Room With {
            .Owner = s, .Port = m.Port, .Fingerprint = m.Fingerprint,
            .Info = New RoomInfo With {
                .Id = _nextRoomId, .Title = title, .Game = m.Game, .MaxPlayers = m.MaxPlayers,
                .Host = s.Name, .HasPassword = m.HasPassword, .Members = New List(Of String) From {s.Name}}}
        _nextRoomId += 1
        _rooms.Add(room)
        s.Room = room
        s.Status = PlayerStatus.Hosting
        s.Conn.Send(New Message(MsgType.RoomOpened) With {.RoomId = room.Info.Id})
        BroadcastPlayers()
        BroadcastRooms()
        Log($"{s.Name} opened game room '{title}' ({m.Game})")
    End Sub

    Private Sub UpdateRoom(s As Session, m As Message)
        If s.Room Is Nothing Then Return
        If GameCode.IsValid(m.Game) Then s.Room.Info.Game = m.Game
        If m.Names IsNot Nothing Then
            s.Room.Info.Members = m.Names.Take(Rules.MaxRoomPlayers).Select(Function(n) Rules.CleanText(n, 40)).ToList()
        End If
        s.Room.Info.HasPassword = m.HasPassword
        BroadcastRooms()
    End Sub

    Private Sub CloseRoom(s As Session)
        If s.Room Is Nothing Then Return
        _rooms.Remove(s.Room)
        Log($"Game room '{s.Room.Info.Title}' closed")
        s.Room = Nothing
        BroadcastRooms()
    End Sub

    ''' <summary>
    ''' Tells the joiner where the host is, and gives both sides a one-time ticket so the host knows
    ''' the joiner really is who they say. Host addresses are not shown to anyone else.
    ''' </summary>
    Private Sub JoinRoom(s As Session, m As Message)
        Dim room = _rooms.FirstOrDefault(Function(r) r.Info.Id = m.RoomId)
        If room Is Nothing Then
            Refuse(s, MsgType.RoomRefused, "That game room has closed.")
            Return
        End If
        If room.Owner Is s Then Return
        If room.Info.Members.Count >= room.Info.MaxPlayers Then
            Refuse(s, MsgType.RoomRefused, "That room is full.")
            Return
        End If

        Dim address = room.Owner.PublicAddress
        If address = "127.0.0.1" AndAlso s.Address <> "127.0.0.1" Then
            ' The host runs on the same computer as this server, so the address that reaches us reaches them.
            address = s.Conn.LocalAddress.ToString()
        End If
        Dim ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(16))
        room.Owner.Conn.Send(New Message(MsgType.RoomTicket) With {.Name = s.Name, .Ticket = ticket})
        s.Conn.Send(New Message(MsgType.RoomAddress) With {
            .RoomId = room.Info.Id, .Address = address, .Port = room.Port,
            .Fingerprint = room.Fingerprint, .Ticket = ticket})
    End Sub

    ' --- Moderation (all inside the lock) ---

    Private Sub Moderate(s As Session, m As Message)
        ' Read the rank from the account, so that a demotion takes effect at once.
        Dim own = _store.FindAccount(s.Name)
        If own Is Nothing Then Return
        Dim rank = Rules.ParseRole(own.Role)
        If rank < Role.Moderator Then
            Notice(s, "You do not have permission to do that.")
            Return
        End If

        If m.Type = MsgType.BanList Then
            Dim bans = _store.BanList().Select(Function(b) New BanInfo With {
                .Name = b.Name, .Reason = b.Reason, .BannedBy = b.BannedBy, .BannedAt = b.BannedAt}).ToList()
            s.Conn.Send(New Message(MsgType.BanList) With {.Bans = bans})
            Return
        End If

        If m.Type = MsgType.Unban Then
            If _store.RemoveBan(m.Target) Then
                Notice(s, m.Target & " is no longer banned.")
                Log($"{s.Name} unbanned {Rules.CleanText(m.Target, 40)}")
            Else
                Notice(s, "That player is not banned.")
            End If
            Return
        End If

        Dim targetAccount = _store.FindAccount(m.Target)
        If targetAccount Is Nothing Then
            Notice(s, "There is no such player.")
            Return
        End If
        Dim targetName = targetAccount.Name
        Dim targetRank = Rules.ParseRole(targetAccount.Role)
        If targetName = s.Name Then
            Notice(s, "You can't do that to yourself.")
            Return
        End If
        If targetRank >= rank AndAlso rank <> Role.SuperAdmin Then
            Notice(s, $"{targetName} has the same rank as you, or higher.")
            Return
        End If
        Dim online = FindOnline(targetName)

        Select Case m.Type
            Case MsgType.Kick
                If online Is Nothing Then
                    Notice(s, targetName & " is not online.")
                    Return
                End If
                Eject(online, "A moderator has removed you from the lobby.")
                Log($"{s.Name} punted {targetName}")

            Case MsgType.Ban
                Dim reason = Rules.CleanText(m.Text, 200)
                If reason.Length = 0 Then
                    Notice(s, "A ban needs a reason.")
                    Return
                End If
                _store.AddBan(New BanInfo With {
                    .Name = targetName, .InstallId = online?.InstallId, .Reason = reason,
                    .BannedBy = s.Name, .BannedAt = Date.UtcNow})
                If online IsNot Nothing Then Eject(online, "You have been banned. Reason: " & reason)
                Notice(s, targetName & " is banned.")
                Log($"{s.Name} banned {targetName}: {reason}")

            Case MsgType.SetRole
                Dim wanted As Role
                If rank < Role.Admin OrElse Not [Enum].TryParse(m.Role, True, wanted) OrElse
                   Not [Enum].IsDefined(wanted) OrElse (wanted >= rank AndAlso rank <> Role.SuperAdmin) Then
                    Notice(s, "You do not have permission to give that rank.")
                    Return
                End If
                ApplyRole(targetName, wanted)
                Notice(s, $"{targetName} now has the rank {wanted}.")
                Log($"{s.Name} set {targetName} to {wanted}")
        End Select
    End Sub

    Private Sub Eject(target As Session, reason As String)
        target.Conn.Send(New Message(MsgType.Kicked) With {.Text = reason})
        SignOut(target)
        target.Conn.CloseAfterSending()
    End Sub

    Private Sub ApplyRole(name As String, role As Role)
        _store.SetRole(name, role)
        Dim online = FindOnline(name)
        If online IsNot Nothing Then
            online.Role = role
            online.Conn.Send(New Message(MsgType.RoleChanged) With {.Role = role.ToString()})
            BroadcastPlayers()
        End If
    End Sub

    ' --- For the server window: the person at the server's keyboard may do anything ---

    Public Sub OperatorSetRole(name As String, role As Role)
        SyncLock _lock
            ApplyRole(name, role)
        End SyncLock
        Log($"Operator set {name} to {role}")
        RaiseEvent StateChanged()
    End Sub

    Public Sub OperatorKick(name As String)
        SyncLock _lock
            Dim online = FindOnline(name)
            If online IsNot Nothing Then Eject(online, "The server operator has removed you from the lobby.")
        End SyncLock
        RaiseEvent StateChanged()
    End Sub

    Public Function SnapshotPlayers() As List(Of PlayerInfo)
        SyncLock _lock
            Return PlayerList()
        End SyncLock
    End Function

    Public Function SnapshotRooms() As List(Of RoomInfo)
        SyncLock _lock
            Return _rooms.Select(Function(r) New RoomInfo With {
                .Id = r.Info.Id, .Title = r.Info.Title, .Game = r.Info.Game, .MaxPlayers = r.Info.MaxPlayers,
                .Host = r.Info.Host, .HasPassword = r.Info.HasPassword, .Members = r.Info.Members.ToList()}).ToList()
        End SyncLock
    End Function

    ' --- Helpers (inside the lock) ---

    Private Function FindOnline(name As String) As Session
        If String.IsNullOrEmpty(name) Then Return Nothing
        Return _sessions.FirstOrDefault(Function(x) String.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
    End Function

    Private Shared Sub Notice(s As Session, text As String)
        s.Conn.Send(New Message(MsgType.Notice) With {.Text = text})
    End Sub

    Private Sub Broadcast(m As Message)
        Dim payload = m.ToBytes()
        For Each s In _sessions
            If s.Name IsNot Nothing Then s.Conn.SendRaw(payload)
        Next
    End Sub

    Private Function PlayerList() As List(Of PlayerInfo)
        Return _sessions.Where(Function(s) s.Name IsNot Nothing).
            OrderBy(Function(s) s.Name, StringComparer.OrdinalIgnoreCase).
            Select(Function(s) New PlayerInfo With {
                .Name = s.Name, .Status = s.Status, .Role = s.Role.ToString(), .Latency = s.Latency}).ToList()
    End Function

    Private Sub BroadcastPlayers()
        Broadcast(New Message(MsgType.Players) With {.Players = PlayerList()})
        ThreadPool.QueueUserWorkItem(Sub(state) RaiseEvent StateChanged())
    End Sub

    Private Function RoomsMessage() As Message
        Return New Message(MsgType.Rooms) With {.Rooms = _rooms.Select(Function(r) r.Info).ToList()}
    End Function

    Private Sub BroadcastRooms()
        Broadcast(RoomsMessage())
        ThreadPool.QueueUserWorkItem(Sub(state) RaiseEvent StateChanged())
    End Sub

    Private Sub OnTimer(state As Object)
        Dim ping = New Message(MsgType.Ping).ToBytes()
        SyncLock _lock
            _ticks += 1
            For Each s In _sessions
                If s.PingSentAt = 0 Then s.PingSentAt = Environment.TickCount64
                s.Conn.SendRaw(ping)
            Next
            If _ticks Mod 3 = 0 Then BroadcastPlayers()
            If _ticks Mod 120 = 0 Then _loginFailures.Clear()
            If _ticks Mod 720 = 0 Then _registrations.Clear()
        End SyncLock
    End Sub

    Private Sub Log(line As String)
        RaiseEvent Logged(line)
    End Sub
End Class
