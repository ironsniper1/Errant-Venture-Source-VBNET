Imports System.IO
Imports System.Net.Sockets
Imports System.Security.Authentication
Imports Message = ErrantVenture.Core.Message

''' <summary>Connecting, logging in, and the lobby.</summary>
Public Class MainForm
    Inherits EvForm

    Private Class PlayerItem
        Public Info As PlayerInfo
        Public Overrides Function ToString() As String
            Return $"({Info.Status}) {Info.Name}" & If(Info.Latency < 0, "", $"  [{Info.Latency} ms]")
        End Function
    End Class

    Private Class RoomItem
        Public Info As RoomInfo
        Public Overrides Function ToString() As String
            Return $"{Info.Members.Count}/{Info.MaxPlayers} {Info.Game} {Info.Title}" & If(Info.HasPassword, "  (password)", "")
        End Function
    End Class

    Private ReadOnly _settings As ClientSettings
    Private ReadOnly _games As Games

    ' Login page
    Private ReadOnly _loginPage As New BufferedTable
    Private ReadOnly _hostBox As New ComboBox With {.BackColor = Look.FieldBack, .ForeColor = Look.Green, .AccessibleName = "Host", .Anchor = AnchorStyles.Left Or AnchorStyles.Right}
    Private ReadOnly _portBox As New NumericUpDown With {.Minimum = 1, .Maximum = 65535, .Width = 90, .BackColor = Look.FieldBack, .ForeColor = Look.Green, .AccessibleName = "Port"}
    Private ReadOnly _nameBox As TextBox = Look.MakeText("User ID", 40)
    Private ReadOnly _passwordBox As TextBox = Look.MakeText("Password", Rules.MaxPasswordLength, True)
    Private ReadOnly _remember As CheckBox = Look.MakeCheck("Remember my password")
    Private ReadOnly _loginButton As Button
    Private ReadOnly _registerButton As Button
    Private ReadOnly _loginStatus As Label = Look.MakeLabel("")

    ' Lobby page
    Private ReadOnly _lobbyPage As New BufferedTable With {.Visible = False}
    Private ReadOnly _players As ListBox = Look.MakeList("Players")
    Private ReadOnly _rooms As ListBox = Look.MakeList("Game Rooms")
    Private ReadOnly _chat As RichTextBox = Look.MakeChat()
    Private ReadOnly _entry As TextBox = Look.MakeText("Message", Rules.MaxChatLength)
    Private ReadOnly _sendButton As Button
    Private ReadOnly _awayButton As Button
    Private ReadOnly _pageButton As Button
    Private ReadOnly _hostButton As Button
    Private ReadOnly _joinButton As Button
    Private ReadOnly _staffPanel As New FlowLayoutPanel With {
        .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoSize = True, .BackColor = Color.Transparent, .Visible = False}
    Private ReadOnly _rankButton As Button
    Private ReadOnly _mute As CheckBox = Look.MakeCheck("Mute Sounds?")
    Private ReadOnly _filterOff As CheckBox = Look.MakeCheck("Disable Language Filter?")
    Private ReadOnly _tips As New ToolTip()
    Private ReadOnly _reconnectTimer As New Timer With {.Interval = 5000}

    Private _lobby As LobbyClient
    Private _name As String
    Private _role As Role
    Private _password As String
    Private _address As String = "127.0.0.1"
    Private _filterWords As New List(Of String)
    Private _busy As Boolean
    Private _loggedIn As Boolean
    Private _away As Boolean
    Private _reconnecting As Boolean
    Private _reconnectsLeft As Integer
    Private _afterWelcome As Message
    Private _room As RoomForm
    Private _pendingHost As RoomHost
    Private _pendingRoom As Message
    Private _joining As RoomInfo
    Private ReadOnly _pages As New Dictionary(Of String, PageForm)

    Public Sub New(settings As ClientSettings)
        _settings = settings
        _games = New Games(settings)
        SuspendLayout()
        StartPosition = FormStartPosition.CenterScreen
        ClientSize = New Size(960, 680)
        MinimumSize = New Size(760, 560)
        BackgroundImage = Look.Picture("connect.jpg")
        BackgroundImageLayout = ImageLayout.Stretch

        _loginButton = Look.MakeButton("Login", AddressOf LoginClicked)
        _registerButton = Look.MakeButton("Register...", AddressOf RegisterClicked)
        _sendButton = Look.MakeButton("Send", AddressOf SendClicked)
        _awayButton = Look.MakeButton("Away", AddressOf AwayClicked)
        _pageButton = Look.MakeButton("Page", AddressOf PageClicked)
        _hostButton = Look.MakeButton("Host Game", AddressOf HostClicked)
        _joinButton = Look.MakeButton("Join Game", AddressOf JoinClicked)
        _rankButton = Look.MakeButton("Change Rank...", AddressOf RankClicked)
        BuildLoginPage()
        BuildLobbyPage()
        Controls.Add(_loginPage)
        Controls.Add(_lobbyPage)
        ResumeLayout(True)

        _hostBox.Items.AddRange(settings.Hosts.ToArray())
        If settings.Hosts.Count > 0 Then _hostBox.Text = settings.Hosts(0)
        _portBox.Value = settings.Port
        _nameBox.Text = settings.UserName
        _passwordBox.Text = settings.Password
        _remember.Checked = settings.ProtectedPassword <> ""
        _mute.Checked = settings.Mute
        _filterOff.Checked = settings.FilterOff
        AddHandler _mute.CheckedChanged, Sub(sender, e) _settings.Mute = _mute.Checked
        AddHandler _filterOff.CheckedChanged, Sub(sender, e) _settings.FilterOff = _filterOff.Checked
        AddHandler _players.SelectedIndexChanged, Sub(sender, e) UpdateButtons()
        AddHandler _players.DoubleClick, Sub(sender, e) PageClicked()
        AddHandler _rooms.SelectedIndexChanged, Sub(sender, e) UpdateButtons()
        AddHandler _rooms.DoubleClick, Sub(sender, e) If _joinButton.Enabled Then JoinClicked()
        AddHandler _rooms.MouseMove, AddressOf ShowRoomTip
        AddHandler _chat.LinkClicked, Sub(sender, e) Look.OpenLink(Me, e.LinkText)
        AddHandler _reconnectTimer.Tick, AddressOf Reconnect
        ShowCaption()
        ShowPage(False)
    End Sub

    Private Sub BuildLoginPage()
        Dim box As New TableLayoutPanel With {
            .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 2,
            .BackColor = Look.Back, .Padding = New Padding(16), .Anchor = AnchorStyles.None}
        box.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        box.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 300))
        box.Controls.Add(Look.MakeLabel("Host"), 0, 0)
        box.Controls.Add(_hostBox, 1, 0)
        box.Controls.Add(Look.MakeLabel("Port"), 0, 1)
        box.Controls.Add(_portBox, 1, 1)
        box.Controls.Add(Look.MakeLabel("User ID"), 0, 2)
        box.Controls.Add(_nameBox, 1, 2)
        box.Controls.Add(Look.MakeLabel("Password"), 0, 3)
        box.Controls.Add(_passwordBox, 1, 3)
        box.Controls.Add(_remember, 1, 4)
        box.Controls.Add(ButtonRow(_loginButton, _registerButton, Look.MakeButton("Settings...", AddressOf SettingsClicked)), 1, 5)
        _loginStatus.MaximumSize = New Size(380, 0)
        _loginStatus.ForeColor = Look.Amber
        box.Controls.Add(_loginStatus, 0, 6)
        box.SetColumnSpan(_loginStatus, 2)
        _loginPage.ColumnCount = 1
        _loginPage.RowCount = 1
        _loginPage.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _loginPage.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        _loginPage.Controls.Add(box)
    End Sub

    Private Sub BuildLobbyPage()
        _staffPanel.Controls.Add(Look.MakeButton("Punt Player", AddressOf PuntClicked))
        _staffPanel.Controls.Add(Look.MakeButton("Ban Player", AddressOf BanClicked))
        _staffPanel.Controls.Add(Look.MakeButton("UnBan Player", Sub() _lobby.Send(New Message(MsgType.BanList))))
        _staffPanel.Controls.Add(_rankButton)
        For Each button As Control In _staffPanel.Controls
            button.MinimumSize = New Size(140, 0)
        Next

        Dim options As New FlowLayoutPanel With {.AutoSize = True, .BackColor = Look.Back}
        options.Controls.AddRange({_mute, _filterOff})

        Dim entryRow As New BufferedTable With {.ColumnCount = 2, .RowCount = 1, .AutoSize = True}
        entryRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        entryRow.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        entryRow.Controls.Add(_entry, 0, 0)
        entryRow.Controls.Add(_sendButton, 1, 0)

        _lobbyPage.ColumnCount = 3
        _lobbyPage.RowCount = 6
        _lobbyPage.Padding = New Padding(10)
        _lobbyPage.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 45))
        _lobbyPage.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 160))
        _lobbyPage.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 55))
        _lobbyPage.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        _lobbyPage.RowStyles.Add(New RowStyle(SizeType.Percent, 50))
        _lobbyPage.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        _lobbyPage.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        _lobbyPage.RowStyles.Add(New RowStyle(SizeType.Percent, 50))
        _lobbyPage.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Dim headings = {Look.MakeLabel("Players"), Look.MakeLabel("Game Rooms")}
        For Each heading In headings
            heading.BackColor = Look.Back
        Next
        _lobbyPage.Controls.Add(headings(0), 0, 0)
        _lobbyPage.Controls.Add(headings(1), 2, 0)
        _lobbyPage.Controls.Add(_players, 0, 1)
        _lobbyPage.Controls.Add(_staffPanel, 1, 1)
        _lobbyPage.Controls.Add(_rooms, 2, 1)
        _lobbyPage.Controls.Add(ButtonRow(_awayButton, _pageButton), 0, 2)
        _lobbyPage.Controls.Add(ButtonRow(_hostButton, _joinButton, Look.MakeButton("Settings...", AddressOf SettingsClicked)), 2, 2)
        _lobbyPage.Controls.Add(options, 0, 3)
        _lobbyPage.SetColumnSpan(options, 3)
        _lobbyPage.Controls.Add(_chat, 0, 4)
        _lobbyPage.SetColumnSpan(_chat, 3)
        _lobbyPage.Controls.Add(entryRow, 0, 5)
        _lobbyPage.SetColumnSpan(entryRow, 3)
    End Sub

    Private Sub ShowPage(lobby As Boolean)
        SuspendLayout()
        _loggedIn = lobby
        BackgroundImage?.Dispose()
        BackgroundImage = Look.Picture(If(lobby, "lobby.jpg", "connect.jpg"))
        _loginPage.Visible = Not lobby
        _lobbyPage.Visible = lobby
        AcceptButton = If(lobby, _sendButton, _loginButton)
        ResumeLayout(True)
        If lobby Then
            _entry.Focus()
        ElseIf _nameBox.Text = "" Then
            ActiveControl = _nameBox
        End If
        UpdateButtons()
    End Sub

    Private Sub ShowCaption()
        Text = "The NRSD Errant Venture - Version " & Rules.AppVersion &
            If(_loggedIn, $" - {_name} on {_hostBox.Text}" & If(_role = Role.User, "", $" ({_role})"), "")
    End Sub

    ' --- Connecting and logging in ---

    Private Sub SetBusy(value As Boolean, Optional status As String = "")
        _busy = value
        For Each control In New Control() {_hostBox, _portBox, _nameBox, _passwordBox, _loginButton, _registerButton}
            control.Enabled = Not value
        Next
        _loginStatus.Text = status
    End Sub

    Private Async Sub LoginClicked()
        If _nameBox.Text.Trim() = "" OrElse _passwordBox.Text = "" Then
            Warn("Enter your User ID and password. If you don't have them yet, press Register.")
            Return
        End If
        _password = _passwordBox.Text
        Await SendAfterConnecting(New Message(MsgType.Login) With {.Name = _nameBox.Text.Trim(), .Password = _password})
    End Sub

    Private Async Sub RegisterClicked()
        Using form As New RegisterForm(_nameBox.Text.Trim())
            If form.ShowDialog(Me) <> DialogResult.OK Then Return
            _nameBox.Text = form.UserName
            _passwordBox.Text = form.Password
            _password = form.Password
            Await SendAfterConnecting(New Message(MsgType.Register) With {.Name = form.UserName, .Password = form.Password})
        End Using
    End Sub

    ''' <summary>Connects if needed, then sends a login or registration once the server has greeted us.</summary>
    Private Async Function SendAfterConnecting(request As Message) As Task
        Dim host = _hostBox.Text.Trim()
        Dim port = CInt(_portBox.Value)
        If Not Rules.IsSafeAddress(host) Then
            Warn("Enter the server's host name or IP address.")
            Return
        End If
        SetBusy(True, $"Connecting to {host}...")
        CloseLobby()

        Dim client As New LobbyClient()
        AddHandler client.Received, Sub(m) OnUi(Sub() If client Is _lobby Then HandleMessage(m))
        AddHandler client.Disconnected, Sub() OnUi(Sub() If client Is _lobby Then LostConnection())
        _lobby = client
        _afterWelcome = request
        Dim problem As String = Nothing
        Try
            Dim trusted = Await client.ConnectAsync(host, port, _settings.InstallId, _settings.AddressOverride,
                                                    Function(fingerprint) TrustServer(host, port, fingerprint))
            If Not trusted Then problem = "Not connected: the server was not trusted."
        Catch ex As Exception When TypeOf ex Is SocketException OrElse TypeOf ex Is IOException OrElse
                                   TypeOf ex Is TimeoutException OrElse TypeOf ex Is AuthenticationException
            problem = $"Could not connect to {host}: {ex.Message}"
        End Try
        If IsDisposed Then Return
        If problem IsNot Nothing Then
            CloseLobby()
            If _reconnecting Then
                _loginStatus.Text = problem
            Else
                SetBusy(False, problem)
            End If
        End If
    End Function

    ''' <summary>
    ''' Remembers each server's certificate the first time. If it changes later, someone may be
    ''' pretending to be the server, so the player has to decide.
    ''' </summary>
    Private Function TrustServer(host As String, port As Integer, fingerprint As String) As Boolean
        If InvokeRequired Then Return Invoke(Function() TrustServer(host, port, fingerprint))
        Dim key = $"{host.ToLowerInvariant()}:{port}"
        Dim known As String = Nothing
        If _settings.KnownServers.TryGetValue(key, known) AndAlso known = fingerprint Then Return True

        Dim answer As DialogResult
        If known Is Nothing Then
            answer = MessageBox.Show(Me,
                $"This is the first time you connect to {key}." & vbCrLf & vbCrLf &
                "Its fingerprint is:" & vbCrLf & Tls.Readable(fingerprint) & vbCrLf & vbCrLf &
                "The server's owner can see the same fingerprint in the server window. Do you trust this server?",
                "New server", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
        Else
            answer = MessageBox.Show(Me,
                $"WARNING: {key} is not the same server you connected to before." & vbCrLf & vbCrLf &
                "Its fingerprint is now:" & vbCrLf & Tls.Readable(fingerprint) & vbCrLf & vbCrLf &
                "Either the server was set up again, or someone is trying to steal your password. " &
                "Check with the server's owner first. Connect anyway?",
                "The server has changed", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
        End If
        If answer <> DialogResult.Yes Then
            StopReconnecting()
            Return False
        End If
        _settings.KnownServers(key) = fingerprint
        _settings.Save()
        Return True
    End Function

    Private Sub CloseLobby()
        Dim old = _lobby
        _lobby = Nothing
        old?.Close()
    End Sub

    Private Sub LostConnection()
        Dim wasIn = _loggedIn
        _lobby = Nothing
        CancelPending()
        If wasIn Then
            ShowPage(False)
            ShowCaption()
            _reconnecting = True
            _reconnectsLeft = 12
            SetBusy(True, "Lost connection - attempting to reconnect to the server...")
            _reconnectTimer.Start()
        ElseIf Not _reconnecting Then
            SetBusy(False, "The server closed the connection.")
        End If
    End Sub

    Private Async Sub Reconnect(sender As Object, e As EventArgs)
        If _lobby IsNot Nothing Then Return
        If _reconnectsLeft <= 0 Then
            StopReconnecting()
            SetBusy(False, "The server could not be reached again.")
            Return
        End If
        _reconnectsLeft -= 1
        Await SendAfterConnecting(New Message(MsgType.Login) With {.Name = _name, .Password = _password})
    End Sub

    Private Sub StopReconnecting()
        _reconnecting = False
        _reconnectTimer.Stop()
    End Sub

    ' --- Messages from the server ---

    Private Sub HandleMessage(m As Message)
        Select Case m.Type
            Case MsgType.Welcome
                _address = If(Rules.IsSafeAddress(m.Address), m.Address, "127.0.0.1")
                _filterWords = If(m.Names, New List(Of String))
                _loginStatus.Text = "Logging in..."
                If _afterWelcome IsNot Nothing Then _lobby.Send(_afterWelcome)
                _afterWelcome = Nothing

            Case MsgType.Registered
                MessageBox.Show(Me, "You have successfully registered", "Successful Registration", MessageBoxButtons.OK, MessageBoxIcon.Information)
                _lobby?.Send(New Message(MsgType.Login) With {.Name = m.Name, .Password = _password})

            Case MsgType.LoginFailed, MsgType.RegisterFailed
                StopReconnecting()
                CloseLobby()
                SetBusy(False, m.Text)

            Case MsgType.LoggedIn : LoggedIn(m)

            Case MsgType.RoleChanged
                _role = Rules.ParseRole(m.Role)
                ShowCaption()
                UpdateButtons()
                AddLine($"Your rank is now {_role}")

            Case MsgType.Kicked
                StopReconnecting()
                CloseLobby()
                CancelPending()
                ShowPage(False)
                ShowCaption()
                SetBusy(False, m.Text)

            Case MsgType.Players : ShowPlayers(If(m.Players, New List(Of PlayerInfo)))
            Case MsgType.Rooms : ShowRooms(If(m.Rooms, New List(Of RoomInfo)))

            Case MsgType.Joined
                Sound("joinlobby.wav")
                AddLine(m.Name & " Enters")

            Case MsgType.Left
                Sound("leavelobby.wav")
                AddLine(m.Name & " Leaves")

            Case MsgType.Chat
                Sound("message.wav")
                Look.AddChatLine(_chat, m.Name, If(m.Name = _name, Look.Green, Look.Blue), Filtered(m.Text), Look.Gray)

            Case MsgType.Notice
                AddLine(m.Text)

            Case MsgType.Page : PageReceived(m)

            Case MsgType.BanList : ShowBans(If(m.Bans, New List(Of BanInfo)))

            Case MsgType.RoomOpened
                If _pendingHost IsNot Nothing Then ShowHostedRoom(m.RoomId)

            Case MsgType.RoomRefused
                CancelPending()
                UpdateButtons()
                Warn(m.Text)

            Case MsgType.RoomTicket : _room?.ExpectGuest(m.Name, m.Ticket)
            Case MsgType.RoomAddress : JoinRoom(m)
        End Select
    End Sub

    Private Sub LoggedIn(m As Message)
        Dim wasReconnecting = _reconnecting
        StopReconnecting()
        _name = m.Name
        _role = Rules.ParseRole(m.Role)
        _away = False
        _awayButton.Text = "Away"

        Dim host = _hostBox.Text.Trim()
        _settings.Hosts.RemoveAll(Function(h) String.Equals(h, host, StringComparison.OrdinalIgnoreCase))
        _settings.Hosts.Insert(0, host)
        _settings.Port = CInt(_portBox.Value)
        _settings.UserName = _name
        _settings.Password = If(_remember.Checked, _password, "")
        _settings.Save()

        SetBusy(False)
        If Not wasReconnecting Then _chat.Clear()
        ShowPage(True)
        ShowCaption()
        If _room IsNot Nothing Then _room.LobbyReconnected()
    End Sub

    Private Sub ShowPlayers(players As List(Of PlayerInfo))
        Dim selected = SelectedPlayer()
        _players.BeginUpdate()
        _players.Items.Clear()
        For Each player In players
            Dim item As New PlayerItem With {.Info = player}
            _players.Items.Add(item)
            If player.Name = selected Then _players.SelectedItem = item
        Next
        _players.EndUpdate()
        UpdateButtons()
    End Sub

    Private Sub ShowRooms(rooms As List(Of RoomInfo))
        Dim selected = SelectedRoom()?.Id
        _rooms.BeginUpdate()
        _rooms.Items.Clear()
        For Each room In rooms
            Dim item As New RoomItem With {.Info = room}
            _rooms.Items.Add(item)
            If selected.HasValue AndAlso room.Id = selected.Value Then _rooms.SelectedItem = item
            If _room IsNot Nothing AndAlso room.Id = _room.RoomId Then _room.GameChanged(room.Game)
        Next
        _rooms.EndUpdate()
        UpdateButtons()
    End Sub

    Private Sub ShowRoomTip(sender As Object, e As MouseEventArgs)
        Dim index = _rooms.IndexFromPoint(e.Location)
        Dim tip = ""
        If index >= 0 AndAlso index < _rooms.Items.Count Then
            Dim info = DirectCast(_rooms.Items(index), RoomItem).Info
            tip = GameCode.DisplayName(info.Game) & vbCrLf & "Host: " & info.Host & vbCrLf &
                String.Join(vbCrLf, info.Members.Where(Function(n) n <> info.Host))
        End If
        If _tips.GetToolTip(_rooms) <> tip Then _tips.SetToolTip(_rooms, tip)
    End Sub

    ' --- Lobby buttons ---

    Private Function SelectedPlayer() As String
        Return TryCast(_players.SelectedItem, PlayerItem)?.Info.Name
    End Function

    Private Function SelectedRoom() As RoomInfo
        Return TryCast(_rooms.SelectedItem, RoomItem)?.Info
    End Function

    Private Sub UpdateButtons()
        Dim inRoom = _room IsNot Nothing OrElse _pendingHost IsNot Nothing OrElse _joining IsNot Nothing
        Dim other = SelectedPlayer() IsNot Nothing AndAlso SelectedPlayer() <> _name
        _pageButton.Enabled = other
        _awayButton.Enabled = Not inRoom
        _hostButton.Enabled = Not inRoom AndAlso Not _away
        _joinButton.Enabled = Not inRoom AndAlso Not _away AndAlso SelectedRoom() IsNot Nothing
        _staffPanel.Visible = _role >= Role.Moderator
        _rankButton.Visible = _role >= Role.Admin
        _staffPanel.Controls(0).Enabled = other
        _staffPanel.Controls(1).Enabled = other
        _rankButton.Enabled = other
    End Sub

    Private Sub SendClicked()
        If _entry.Text.Trim() = "" Then Return
        _lobby.Send(New Message(MsgType.Chat) With {.Text = _entry.Text})
        _entry.Clear()
    End Sub

    Private Sub AwayClicked()
        _away = Not _away
        _awayButton.Text = If(_away, "Back", "Away")
        _lobby.Send(New Message(MsgType.SetStatus) With {.Status = If(_away, PlayerStatus.Away, PlayerStatus.Lurking)})
        UpdateButtons()
    End Sub

    Private Sub SettingsClicked()
        Using form As New SettingsForm(_settings)
            form.ShowDialog(Me)
        End Using
    End Sub

    ' --- Paging ---

    Private Sub PageClicked()
        Dim target = SelectedPlayer()
        If target Is Nothing OrElse target = _name Then Return
        PageWindow(target).Activate()
    End Sub

    Private Function PageWindow(peer As String) As PageForm
        Dim form As PageForm = Nothing
        If _pages.TryGetValue(peer, form) Then Return form
        form = New PageForm(peer)
        AddHandler form.SendPage, Sub(target, text) _lobby?.Send(New Message(MsgType.Page) With {.Target = target, .Text = text})
        AddHandler form.FormClosed, Sub(sender, e) _pages.Remove(peer)
        _pages(peer) = form
        form.Show(Me)
        Return form
    End Function

    Private Sub PageReceived(m As Message)
        Dim own = m.Name = _name
        Dim peer = If(own, m.Target, m.Name)
        If Not own Then Sound("bing.wav")
        PageWindow(peer).ShowLine(m.Name, own, Filtered(m.Text))
        Look.AddChatLine(_chat, If(own, "page to ", "page from ") & peer, Look.Amber, Filtered(m.Text), Look.Gray)
    End Sub

    ' --- Moderators ---

    Private Sub PuntClicked()
        Dim target = SelectedPlayer()
        If target Is Nothing Then Return
        If Confirm($"Are you sure you want to punt {target}?") Then _lobby.Send(New Message(MsgType.Kick) With {.Target = target})
    End Sub

    Private Sub BanClicked()
        Dim target = SelectedPlayer()
        If target Is Nothing Then Return
        Dim reason = InputForm.Ask(Me, $"Reason for banning {target}?", 200)
        If Not String.IsNullOrWhiteSpace(reason) Then _lobby.Send(New Message(MsgType.Ban) With {.Target = target, .Text = reason})
    End Sub

    Private Sub RankClicked()
        Dim target = SelectedPlayer()
        If target Is Nothing Then Return
        Dim menu As New ContextMenuStrip()
        For Each rank In [Enum].GetValues(Of Role)()
            If rank >= _role AndAlso _role <> Role.SuperAdmin Then Continue For
            Dim wanted = rank
            menu.Items.Add($"Make {target} a {wanted}", Nothing,
                Sub(sender, e)
                    If Confirm($"Change {target}'s rank to {wanted}?") Then
                        _lobby?.Send(New Message(MsgType.SetRole) With {.Target = target, .Role = wanted.ToString()})
                    End If
                End Sub)
        Next
        menu.Show(_rankButton, New Point(0, _rankButton.Height))
    End Sub

    Private Sub ShowBans(bans As List(Of BanInfo))
        Using form As New BannedForm(bans)
            If form.ShowDialog(Me) = DialogResult.OK AndAlso form.SelectedName IsNot Nothing Then
                _lobby?.Send(New Message(MsgType.Unban) With {.Target = form.SelectedName})
            End If
        End Using
    End Sub

    Private Function Confirm(question As String) As Boolean
        Return MessageBox.Show(Me, question, "Errant Venture Main Computer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes
    End Function

    ' --- Game rooms ---

    Private Sub HostClicked()
        Dim installed = GameCode.All.Where(Function(code) _games.PathOf(code) <> "").ToList()
        If installed.Count = 0 Then
            Warn("You can't host a game because none of the supported games was found. If you have one, choose its program in Settings.")
            Return
        End If
        Using form As New ConfigureGameForm(installed)
            If form.ShowDialog(Me) <> DialogResult.OK OrElse Not _loggedIn Then Return
            Dim host As New RoomHost(_name, form.MaxPlayers) With {.Password = form.RoomPassword}
            Try
                host.Start(_settings.RoomPort)
            Catch ex As SocketException
                Warn($"Port {_settings.RoomPort} could not be opened, so nobody would be able to join: {ex.Message}" & vbCrLf & vbCrLf &
                     "You can choose another game room port in Settings.")
                Return
            End Try
            _pendingHost = host
            _pendingRoom = RoomForm.OpenMessage(host, form.Title, form.Game, form.MaxPlayers)
            _lobby.Send(_pendingRoom)
            UpdateButtons()
        End Using
    End Sub

    Private Sub ShowHostedRoom(roomId As Integer)
        Dim host = _pendingHost
        Dim request = _pendingRoom
        _pendingHost = Nothing
        _pendingRoom = Nothing
        ShowRoom(New RoomForm(_settings, _games, _name, _filterWords, roomId, request.Title, request.Game, request.MaxPlayers, host) With {
            .HostedAddress = _address})
    End Sub

    Private Sub JoinClicked()
        Dim room = SelectedRoom()
        If room Is Nothing Then Return
        If _games.PathOf(room.Game) = "" AndAlso Not Confirm(
            $"That gameroom is for {GameCode.DisplayName(room.Game)}, which was not found on this computer. Join anyway?") Then Return
        _joining = room
        _lobby.Send(New Message(MsgType.RoomJoin) With {.RoomId = room.Id})
        UpdateButtons()
    End Sub

    Private Async Sub JoinRoom(directions As Message)
        Dim room = _joining
        _joining = Nothing
        If room Is Nothing OrElse _room IsNot Nothing Then Return
        Dim form As New RoomForm(_settings, _games, _name, _filterWords, room.Id, room.Title, room.Game, room.MaxPlayers, Nothing)
        ShowRoom(form)
        _lobby?.Send(New Message(MsgType.SetStatus) With {.Status = PlayerStatus.Guest})
        Await form.JoinAsync(directions)
    End Sub

    Private Sub ShowRoom(form As RoomForm)
        _room = form
        AddHandler form.ToLobby, Sub(m) _lobby?.Send(m)
        AddHandler form.FormClosed,
            Sub(sender, e)
                _room = Nothing
                UpdateButtons()
            End Sub
        form.Show()
        UpdateButtons()
    End Sub

    Private Sub CancelPending()
        _pendingHost?.Close()
        _pendingHost = Nothing
        _pendingRoom = Nothing
        _joining = Nothing
    End Sub

    ' --- Helpers ---

    Private Function Filtered(text As String) As String
        Return If(_settings.FilterOff, text, Rules.ApplyFilter(text, _filterWords))
    End Function

    Private Sub Sound(name As String)
        If Not _settings.Mute AndAlso (_room Is Nothing OrElse Not _room.IsPlaying) Then Look.PlaySound(name)
    End Sub

    Private Sub AddLine(text As String)
        Look.AddChatLine(_chat, Nothing, Look.Gray, text, Look.Gray)
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _reconnectTimer.Stop()
        If _room IsNot Nothing Then
            _room.IsPlaying = False
            _room.Close()
        End If
        CancelPending()
        _settings.Save()
        CloseLobby()
        MyBase.OnFormClosed(e)
    End Sub
End Class
