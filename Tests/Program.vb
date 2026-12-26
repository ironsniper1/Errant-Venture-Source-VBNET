Imports System.Collections.Concurrent
Imports System.IO
Imports System.Net.Sockets
Imports System.Text

''' <summary>
''' End-to-end tests: a real server and real clients on this computer, using a temporary folder
''' and free ports. Run with: dotnet run --project Tests
''' </summary>
Public Module Program
    ''' <summary>Run just one group: lobby, staff, rooms or hardening. Groups do not depend on each other.</summary>
    Private _only As String
    Private _failed As Integer
    Private _passed As Integer
    Private _root As String
    Private _server As LobbyServer
    Private _store As DataStore
    Private ReadOnly _log As New ConcurrentQueue(Of String)

    Public Function Main(args As String()) As Integer
        If args.Length > 0 Then _only = args(0)
        Return RunAll().GetAwaiter().GetResult()
    End Function

    Private Async Function RunAll() As Task(Of Integer)
        _root = Path.Combine(Path.GetTempPath(), "ev-tests-" & Guid.NewGuid().ToString("N"))
        Try
            _store = New DataStore(Path.Combine(_root, "server"))
            File.WriteAllText(_store.PathOf("filter.txt"), "frell" & vbCrLf)
            _store.ReloadFilter()
            _server = New LobbyServer(_store)
            AddHandler _server.Logged, Sub(line) _log.Enqueue(line)
            _server.Start(0)

            Await Run("lobby", "Rules", AddressOf RulesTest)
            Await Run("lobby", "Game command lines match the original", AddressOf CommandLines)
            Await Run("lobby", "Register, log in, chat", AddressOf BasicLobby)
            Await Run("lobby", "Untrusted server gets nothing", AddressOf Untrusted)
            Await Run("lobby", "Second login replaces the first", AddressOf DuplicateLogin)
            Await Run("lobby", "Paging and status", AddressOf Paging)
            Await Run("staff", "Only staff can moderate", AddressOf Moderation)
            Await Run("staff", "Bans cover account and computer", AddressOf Bans)
            Await Run("rooms", "Game room", AddressOf Rooms)
            Await Run("rooms", "Room vanishes with its host", AddressOf HostDrops)
            Await Run("hardening", "Garbage does not hurt the server", AddressOf Garbage)
            Await Run("hardening", "Repeated bad passwords are cut off", AddressOf BruteForce)
            Await Run("hardening", "Import from the VB6 server", AddressOf Import)
            Await Run("hardening", "No readable passwords on disk or in the log", AddressOf Secrets)
        Finally
            _server?.Stop()
            Try
                Directory.Delete(_root, True)
            Catch ex As IOException
            End Try
        End Try
        Console.WriteLine()
        Console.WriteLine($"{_passed} passed, {_failed} failed")
        Return If(_failed = 0, 0, 1)
    End Function

    Private Async Function Run(group As String, name As String, test As Func(Of Task)) As Task
        If _only IsNot Nothing AndAlso _only <> group Then Return
        Try
            Await test()
            _passed += 1
            Console.WriteLine("PASS  " & name)
        Catch ex As Exception
            _failed += 1
            Console.WriteLine("FAIL  " & name & ": " & ex.Message)
        End Try
    End Function

    Private Sub Check(condition As Boolean, what As String)
        If Not condition Then Throw New Exception(what)
    End Sub

    ' --- A scripted client ---

    Private Class Player
        Public ReadOnly Client As New LobbyClient()
        Public ReadOnly Inbox As New List(Of Message)
        Public InstallId As String = Guid.NewGuid().ToString("N")
        Public Closed As Boolean

        Public Async Function Connect() As Task
            AddHandler Client.Received,
                Sub(m)
                    SyncLock Inbox
                        Inbox.Add(m)
                    End SyncLock
                End Sub
            AddHandler Client.Disconnected, Sub() Closed = True
            Dim ok = Await Client.ConnectAsync("127.0.0.1", _server.Port, InstallId, Nothing, Function(f) f = _server.Fingerprint)
            Check(ok, "connect refused")
            Await Expect(MsgType.Welcome)
        End Function

        ''' <summary>Waits for a message, and removes it and everything before it.</summary>
        Public Async Function Expect(type As String, Optional where As Func(Of Message, Boolean) = Nothing) As Task(Of Message)
            For i = 1 To 400
                SyncLock Inbox
                    Dim index = Inbox.FindIndex(Function(m) m.Type = type AndAlso (where Is Nothing OrElse where(m)))
                    If index >= 0 Then
                        Dim found = Inbox(index)
                        Inbox.RemoveRange(0, index + 1)
                        Return found
                    End If
                End SyncLock
                Await Task.Delay(20)
            Next
            Throw New Exception("never received " & type)
        End Function

        Public Async Function ExpectClosed() As Task
            For i = 1 To 400
                If Closed Then Return
                Await Task.Delay(20)
            Next
            Throw New Exception("connection stayed open")
        End Function

        Public Sub Send(type As String, Optional target As String = Nothing, Optional text As String = Nothing)
            Client.Send(New Message(type) With {.Target = target, .Text = text})
        End Sub

        Public Sub Login(name As String, password As String)
            Client.Send(New Message(MsgType.Login) With {.Name = name, .Password = password})
        End Sub
    End Class

    Private Const Password = "correct horse 42"

    Private Async Function Join(name As String, Optional rank As Role = Role.User) As Task(Of Player)
        If _store.FindAccount(name) Is Nothing Then _store.AddAccount(name, PasswordHash.Create(Password), rank)
        Dim p As New Player()
        Await p.Connect()
        p.Login(name, Password)
        Await p.Expect(MsgType.LoggedIn)
        Return p
    End Function

    Private Async Function WaitUntil(condition As Func(Of Boolean), what As String) As Task
        For i = 1 To 400
            If condition() Then Return
            Await Task.Delay(20)
        Next
        Throw New Exception(what)
    End Function

    ' --- Tests ---

    Private Function RulesTest() As Task
        For Each good In {"10.0.0.1", "example.com", "my-host", "::1"}
            Check(Rules.IsSafeAddress(good), good & " should be accepted")
        Next
        For Each bad In {"", "a b", "1.2.3.4"" /x", "host;calc", "..", "a/b", "host" & vbLf}
            Check(Not Rules.IsSafeAddress(bad), "'" & bad & "' should be refused")
        Next
        Check(Rules.CheckNewName("TRA_Stresser") Is Nothing, "original style name")
        Check(Rules.CheckNewName("TFA_Sith Dan") Is Nothing, "name with a space")
        Check(Rules.CheckNewName("Trailing" & vbLf) IsNot Nothing, "trailing newline")
        Check(Rules.CheckNewName("ab") IsNot Nothing, "short name")
        Check(Rules.CheckNewName("a" & ChrW(30) & "bc") IsNot Nothing, "control character")
        Check(Rules.ApplyFilter("What the FRELL", {"frell"}) = "What the Smurf", "filter")
        Return Task.CompletedTask
    End Function

    Private Function CommandLines() As Task
        Check(Client.Games.HostArguments("XVT", "1.2.3.4") = "ishost /""a=1.2.3.4"" /""n=host""", "XVT host")
        Check(Client.Games.HostArguments("BOP", "1.2.3.4") = "ishost /""a=1.2.3.4"" /""n=host"" /""skipintro""", "BOP host")
        Check(Client.Games.HostArguments("XWA", "1.2.3.4") = "ishost /""a=1.2.3.4"" /""n=host"" /""skipintro""", "XWA host")
        Check(Client.Games.GuestArguments("XVT", "1.2.3.4") = "isclient /""a=1.2.3.4"" /""n=client""", "XVT guest")
        Check(Client.Games.GuestArguments("BOP", "1.2.3.4") = "isclient /""a=1.2.3.4"" /""n=client""", "BOP guest")
        Check(Client.Games.GuestArguments("XWA", "1.2.3.4") = "isclient /""a=1.2.3.4"" /""n=client"" /""skipintro""", "XWA guest")
        Return Task.CompletedTask
    End Function

    Private Async Function BasicLobby() As Task
        Dim a As New Player()
        Await a.Connect()
        a.Client.Send(New Message(MsgType.Register) With {.Name = "Alpha", .Password = "short"})
        Await a.Expect(MsgType.RegisterFailed)
        a.Client.Send(New Message(MsgType.Register) With {.Name = "Alpha", .Password = Password})
        Await a.Expect(MsgType.Registered)
        a.Client.Send(New Message(MsgType.Register) With {.Name = "ALPHA", .Password = Password})
        Await a.Expect(MsgType.RegisterFailed)
        a.Send(MsgType.Chat, text:="not logged in yet")
        a.Login("Alpha", "wrong password")
        Await a.Expect(MsgType.LoginFailed)
        a.Login("alpha", Password)
        Check((Await a.Expect(MsgType.LoggedIn)).Name = "Alpha", "name keeps its registered spelling")

        Dim b = Await Join("Bravo")
        Await a.Expect(MsgType.Joined, Function(m) m.Name = "Bravo")
        b.Send(MsgType.Chat, text:="  hello " & ChrW(3) & " <b>there</b> ")
        Dim said = Await a.Expect(MsgType.Chat)
        Check(said.Name = "Bravo" AndAlso said.Text = "hello   <b>there</b>", "chat text was '" & said.Text & "'")
        For i = 1 To 30
            b.Send(MsgType.Chat, text:="flood")
        Next
        Await b.Expect(MsgType.Notice, Function(m) m.Text.Contains("too quickly"))
        b.Client.Close()
        Await a.Expect(MsgType.Left, Function(m) m.Name = "Bravo")
        a.Client.Close()
    End Function

    Private Async Function Untrusted() As Task
        Dim client As New LobbyClient()
        Dim ok = Await client.ConnectAsync("127.0.0.1", _server.Port, "x", Nothing, Function(f) False)
        Check(Not ok AndAlso Not client.IsConnected, "should not be connected")
    End Function

    Private Async Function DuplicateLogin() As Task
        Dim first = Await Join("Charlie")
        Dim second = Await Join("Charlie")
        Await first.Expect(MsgType.Kicked)
        Await first.ExpectClosed()
        Await Task.Delay(200)
        Check(_server.SnapshotPlayers().Where(Function(p) p.Name = "Charlie").Count() = 1, "exactly one Charlie")
        second.Send(MsgType.Chat, text:="still here")
        Await second.Expect(MsgType.Chat)
        second.Client.Close()
    End Function

    Private Async Function Paging() As Task
        Dim a = Await Join("Alpha")
        Dim b = Await Join("Bravo")
        Dim c = Await Join("Charlie")
        a.Send(MsgType.Page, "Bravo", "psst")
        Dim page = Await b.Expect(MsgType.Page)
        Check(page.Name = "Alpha" AndAlso page.Text = "psst", "page content")
        Await a.Expect(MsgType.Page, Function(m) m.Target = "Bravo")
        b.Client.Send(New Message(MsgType.SetStatus) With {.Status = PlayerStatus.Playing})
        Await a.Expect(MsgType.Players, Function(m) m.Players.Any(Function(p) p.Name = "Bravo" AndAlso p.Status = "P"))
        a.Send(MsgType.Page, "Bravo", "busy?")
        Await a.Expect(MsgType.Notice, Function(m) m.Text.Contains("in a game"))
        SyncLock c.Inbox
            Check(Not c.Inbox.Any(Function(m) m.Type = MsgType.Page), "pages are private")
        End SyncLock
        Check(Not _log.Any(Function(line) line.Contains("psst")), "pages are not logged")
        For Each p In {a, b, c}
            p.Client.Close()
        Next
    End Function

    Private Async Function Moderation() As Task
        Dim user = Await Join("PlainUser")
        Dim moderator = Await Join("ModUser", Role.Moderator)
        Dim admin = Await Join("AdminUser", Role.Admin)
        Dim victim = Await Join("Victim")

        user.Send(MsgType.Kick, "Victim")
        Await user.Expect(MsgType.Notice, Function(m) m.Text.Contains("permission"))
        user.Client.Send(New Message(MsgType.SetRole) With {.Name = "AdminUser", .Target = "PlainUser", .Role = "SuperAdmin"})
        Await user.Expect(MsgType.Notice, Function(m) m.Text.Contains("permission"))
        moderator.Send(MsgType.Kick, "AdminUser")
        Await moderator.Expect(MsgType.Notice, Function(m) m.Text.Contains("rank"))
        moderator.Client.Send(New Message(MsgType.SetRole) With {.Target = "Victim", .Role = "Moderator"})
        Await moderator.Expect(MsgType.Notice, Function(m) m.Text.Contains("permission"))
        admin.Client.Send(New Message(MsgType.SetRole) With {.Target = "Victim", .Role = "Admin"})
        Await admin.Expect(MsgType.Notice, Function(m) m.Text.Contains("permission"))
        Check(_store.FindAccount("Victim").Role = "User", "Victim is still a user")

        admin.Client.Send(New Message(MsgType.SetRole) With {.Target = "Victim", .Role = "Moderator"})
        Check((Await victim.Expect(MsgType.RoleChanged)).Role = "Moderator", "promotion")
        admin.Client.Send(New Message(MsgType.SetRole) With {.Target = "Victim", .Role = "User"})
        Await victim.Expect(MsgType.RoleChanged)
        victim.Send(MsgType.Kick, "PlainUser")
        Await victim.Expect(MsgType.Notice, Function(m) m.Text.Contains("permission"))

        moderator.Send(MsgType.Kick, "Victim")
        Await victim.Expect(MsgType.Kicked)
        Await victim.ExpectClosed()
        For Each p In {user, moderator, admin}
            p.Client.Close()
        Next
    End Function

    Private Async Function Bans() As Task
        Dim moderator = Await Join("ModUser", Role.Moderator)
        Dim target = Await Join("Troll")
        moderator.Send(MsgType.Ban, "Troll", "being a troll")
        Await target.Expect(MsgType.Kicked, Function(m) m.Text.Contains("being a troll"))

        Dim otherComputer As New Player()
        Await otherComputer.Connect()
        otherComputer.Login("Troll", Password)
        Await otherComputer.Expect(MsgType.LoginFailed, Function(m) m.Text.Contains("banned"))

        Dim sameComputer As New Player With {.InstallId = target.InstallId}
        Await sameComputer.Connect()
        sameComputer.Client.Send(New Message(MsgType.Register) With {.Name = "Troll2", .Password = Password})
        Await sameComputer.Expect(MsgType.RegisterFailed)

        moderator.Send(MsgType.BanList)
        Dim list = Await moderator.Expect(MsgType.BanList)
        Check(list.Bans.Count = 1 AndAlso list.Bans(0).BannedBy = "ModUser", "ban list")
        Check(list.Bans(0).InstallId Is Nothing, "computer ids stay on the server")
        moderator.Send(MsgType.Unban, "Troll")
        Await moderator.Expect(MsgType.Notice, Function(m) m.Text.Contains("no longer"))
        otherComputer.Login("Troll", Password)
        Await otherComputer.Expect(MsgType.LoggedIn)
        For Each p In {moderator, otherComputer, sameComputer}
            p.Client.Close()
        Next
    End Function

    Private Class GuestProbe
        Public ReadOnly Room As New RoomGuest()
        Public Members As New List(Of String)
        Public ReadOnly Chat As New ConcurrentQueue(Of String)
        Public Launched As String
        Public AskedPassword As Boolean
        Public Ended As String

        Public Sub New()
            AddHandler Room.MembersChanged, Sub(n) Members = n
            AddHandler Room.ChatReceived, Sub(n, t) Chat.Enqueue(n & ":" & t)
            AddHandler Room.LaunchRequested, Sub(g) Launched = g
            AddHandler Room.PasswordNeeded, Sub() AskedPassword = True
            AddHandler Room.Ended, Sub(r) Ended = r
        End Sub
    End Class

    Private Async Function Rooms() As Task
        Dim a = Await Join("Alpha")
        Dim b = Await Join("Bravo")
        Dim c = Await Join("Charlie")
        Dim host As New RoomHost("Alpha", 2) With {.Password = "sesame"}
        host.Start(0)
        Dim hostChat As New ConcurrentQueue(Of String)
        AddHandler host.ChatReceived, Sub(n, t) hostChat.Enqueue(n & ":" & t)
        AddHandler host.MembersChanged, Sub(n) a.Client.Send(New Message(MsgType.RoomUpdate) With {.Game = "XWA", .Names = n, .HasPassword = True})
        AddHandler a.Client.Received, Sub(m) If m.Type = MsgType.RoomTicket Then host.ExpectGuest(m.Name, m.Ticket)

        a.Client.Send(New Message(MsgType.RoomOpen) With {
            .Title = "Friday Melee", .Game = "XWA", .MaxPlayers = 2, .Port = host.Port, .Fingerprint = host.Fingerprint, .HasPassword = True})
        Dim id = (Await a.Expect(MsgType.RoomOpened)).RoomId
        Dim listed = Await b.Expect(MsgType.Rooms, Function(m) m.Rooms IsNot Nothing AndAlso m.Rooms.Any(Function(r) r.Id = id))
        Check(listed.Rooms(0).HasPassword AndAlso listed.Address Is Nothing, "room listing")
        c.Client.Send(New Message(MsgType.RoomOpen) With {
            .Title = "friday melee", .Game = "XVT", .MaxPlayers = 4, .Port = 5000, .Fingerprint = host.Fingerprint})
        Await c.Expect(MsgType.RoomRefused)

        b.Client.Send(New Message(MsgType.RoomJoin) With {.RoomId = id})
        Dim directions = Await b.Expect(MsgType.RoomAddress)
        Check(directions.Address = "127.0.0.1" AndAlso directions.Port = host.Port, "directions")

        Dim guest As New GuestProbe()
        Await guest.Room.JoinAsync(directions)
        Await WaitUntil(Function() guest.AskedPassword, "password was not asked for")
        guest.Room.SendPassword("sesame")
        Await WaitUntil(Function() guest.Members.Count = 2, "guest was not let in")
        Check(guest.Members(1) = "Bravo", "the ticket decides the name")
        Await c.Expect(MsgType.Rooms, Function(m) m.Rooms.Any(Function(r) r.Id = id AndAlso r.Members.Count = 2))
        c.Client.Send(New Message(MsgType.RoomJoin) With {.RoomId = id})
        Await c.Expect(MsgType.RoomRefused, Function(m) m.Text.Contains("full"))

        guest.Room.SendChat("ready")
        host.SendChat("go")
        Await WaitUntil(Function() hostChat.Contains("Bravo:ready") AndAlso guest.Chat.Contains("Alpha:go"), "room chat")
        host.LaunchGame("XWA")
        Await WaitUntil(Function() guest.Launched = "XWA", "launch signal")

        Dim impostor As New GuestProbe()
        Await impostor.Room.JoinAsync(New Message(MsgType.RoomAddress) With {
            .Address = "127.0.0.1", .Port = host.Port, .Fingerprint = host.Fingerprint, .Ticket = "made up"})
        Await WaitUntil(Function() impostor.Ended IsNot Nothing, "a made-up ticket was accepted")

        Dim refused = False
        Try
            Await New GuestProbe().Room.JoinAsync(New Message(MsgType.RoomAddress) With {
                .Address = "127.0.0.1", .Port = host.Port, .Fingerprint = New String("0"c, 64), .Ticket = "x"})
        Catch ex As InvalidOperationException
            refused = True
        End Try
        Check(refused, "a wrong host certificate was accepted")

        host.RemoveGuest("Bravo")
        Await WaitUntil(Function() guest.Ended IsNot Nothing, "guest was not removed")
        Check(guest.Ended.Contains("removed you"), "reason was: " & guest.Ended)
        Await WaitUntil(Function() host.MemberNames().Count = 1, "guest is still listed")

        b.Client.Send(New Message(MsgType.RoomJoin) With {.RoomId = id})
        Dim again As New GuestProbe()
        Await again.Room.JoinAsync(Await b.Expect(MsgType.RoomAddress))
        Await WaitUntil(Function() again.AskedPassword, "password was not asked for again")
        again.Room.SendPassword("wrong")
        Await WaitUntil(Function() again.Ended = "Incorrect password.", "a wrong password was accepted")

        a.Send(MsgType.RoomClose)
        Await b.Expect(MsgType.Rooms, Function(m) m.Rooms.Count = 0)
        host.Close()
        For Each p In {a, b, c}
            p.Client.Close()
        Next
    End Function

    Private Async Function HostDrops() As Task
        Dim a = Await Join("Alpha")
        Dim b = Await Join("Bravo")
        a.Client.Send(New Message(MsgType.RoomOpen) With {
            .Title = "Doomed", .Game = "XVT", .MaxPlayers = 4, .Port = 2304, .Fingerprint = New String("A"c, 64)})
        Await b.Expect(MsgType.Rooms, Function(m) m.Rooms.Count = 1)
        a.Client.Close()
        Await b.Expect(MsgType.Rooms, Function(m) m.Rooms.Count = 0)
        b.Client.Close()
    End Function

    Private Async Function Garbage() As Task
        For Each payload In {Encoding.ASCII.GetBytes("####(L)Alpha" & ChrW(30) & "pw" & ChrW(3)), New Byte(5000) {}, Array.Empty(Of Byte)()}
            Using raw As New TcpClient()
                Await raw.ConnectAsync("127.0.0.1", _server.Port)
                If payload.Length > 0 Then Await raw.GetStream().WriteAsync(payload, 0, payload.Length)
            End Using
        Next
        ' Properly encrypted, but not a sensible message.
        Dim odd = Await Tls.ConnectAsync("127.0.0.1", _server.Port)
        Dim huge = BitConverter.GetBytes(Integer.MaxValue)
        Await odd.Stream.WriteAsync(huge, 0, 4)
        Dim junk = Await Tls.ConnectAsync("127.0.0.1", _server.Port)
        Await junk.Stream.WriteAsync(New Byte() {3, 0, 0, 0, 1, 2, 3}, 0, 7)
        Await Task.Delay(300)
        odd.Client.Dispose()
        junk.Client.Dispose()

        Dim a = Await Join("Alpha")
        a.Client.Send(New Message("nonsense"))
        a.Client.Send(New Message(MsgType.RoomOpen))
        Await a.Expect(MsgType.RoomRefused)
        a.Send(MsgType.Chat, text:="fine")
        Await a.Expect(MsgType.Chat)
        a.Client.Close()
    End Function

    Private Async Function Import() As Task
        For Each name In {"Alpha", "Bravo"}
            _store.AddAccount(name, PasswordHash.Create(Password))
        Next
        Dim old = Path.Combine(_root, "old")
        Directory.CreateDirectory(old)
        Dim rs = ChrW(30)
        File.WriteAllText(Path.Combine(old, "pwdfile.dat"), $"TRA_Old{rs}oldpass{vbCrLf}Alpha{rs}takeover{vbCrLf}broken line{vbCrLf}")
        File.WriteAllText(Path.Combine(old, "admin.dat"), $"TRA_Old{rs}SUPERADMIN{vbCrLf}Bravo{rs}SUPERADMIN{vbCrLf}")
        File.WriteAllText(Path.Combine(old, "banned.dat"), $"00-11-22-33-44-55{rs}BadGuy Reason: spam - TRA_Old{vbCrLf}")
        File.WriteAllText(Path.Combine(old, "filter.dat"), "frell" & vbCrLf & "dren" & vbCrLf)
        Dim summary = _store.ImportLegacy(old)
        Check(summary = "Imported 1 accounts, 1 staff roles, 1 bans and 1 filter words.", summary)
        Check(_store.FindAccount("Bravo").Role = "User", "existing accounts gain no rank")
        Check(_store.FindBan("badguy", Nothing).Reason = "spam - TRA_Old", "ban reason")
        Check(Not _store.FindAccount("Alpha").Password.Matches("takeover"), "existing password was replaced")

        Dim reloaded As New DataStore(_store.Folder)
        Check(reloaded.FindAccount("tra_old").Password.Matches("oldpass"), "accounts survive a restart")
        Check(reloaded.FilterWords().Count = 2, "filter words")
        Dim p As New Player()
        Await p.Connect()
        p.Login("TRA_Old", "oldpass")
        Check((Await p.Expect(MsgType.LoggedIn)).Role = "SuperAdmin", "imported player can log in with rank")
        p.Client.Close()
    End Function

    Private Async Function BruteForce() As Task
        Dim p As New Player()
        Await p.Connect()
        For i = 1 To 5
            p.Login("Alpha", "guess" & i.ToString())
            Await p.Expect(MsgType.LoginFailed)
        Next
        p.Login("Alpha", Password)
        Await p.Expect(MsgType.LoginFailed, Function(m) m.Text.Contains("Too many"))
        Await p.ExpectClosed()
    End Function

    Private Function Secrets() As Task
        For Each file In Directory.GetFiles(_store.Folder, "*", SearchOption.AllDirectories)
            Dim text = IO.File.ReadAllText(file)
            Check(Not text.Contains(Password) AndAlso Not text.Contains("oldpass"), "password found in " & file)
        Next
        Check(Not _log.Any(Function(line) line.Contains(Password) OrElse line.Contains("guess")), "password found in the log")
        Return Task.CompletedTask
    End Function
End Module
