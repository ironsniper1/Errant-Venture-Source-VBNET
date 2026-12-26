''' <summary>The client's side of the lobby connection, without any user interface.</summary>
Public NotInheritable Class LobbyClient
    Private Const MaxServerMessage = 1024 * 1024

    Private _connection As Connection

    ''' <summary>Raised on a background thread for every message except pings.</summary>
    Public Event Received(message As Message)
    ''' <summary>Raised once, on a background thread, when an open connection ends.</summary>
    Public Event Disconnected()

    Public ReadOnly Property IsConnected As Boolean
        Get
            Return _connection IsNot Nothing AndAlso Not _connection.IsClosed
        End Get
    End Property

    ''' <param name="trust">Given the server's fingerprint; nothing is sent unless it returns True.</param>
    ''' <returns>False when the fingerprint was not trusted.</returns>
    Public Async Function ConnectAsync(host As String, port As Integer, installId As String,
                                       addressOverride As String, trust As Func(Of String, Boolean)) As Task(Of Boolean)
        Dim result = Await Tls.ConnectAsync(host, port)
        If Not trust(result.Fingerprint) Then
            result.Client.Dispose()
            Return False
        End If
        _connection = New Connection(result.Client, result.Stream, MaxServerMessage)
        Dim ignored = RunAsync(_connection)
        Send(New Message(MsgType.Hello) With {
            .Version = Rules.AppVersion, .InstallId = installId,
            .Address = If(String.IsNullOrWhiteSpace(addressOverride), Nothing, addressOverride)})
        Return True
    End Function

    Private Async Function RunAsync(connection As Connection) As Task
        Await connection.RunAsync(
            Function(m)
                If m.Type = MsgType.Ping Then
                    connection.Send(New Message(MsgType.Pong))
                Else
                    RaiseEvent Received(m)
                End If
                Return Task.CompletedTask
            End Function).ConfigureAwait(False)
        RaiseEvent Disconnected()
    End Function

    Public Sub Send(message As Message)
        _connection?.Send(message)
    End Sub

    Public Sub Close()
        _connection?.Close()
    End Sub
End Class
