Imports System.ComponentModel
Imports System.IO
Imports System.Net.Sockets
Imports System.Security.Authentication
Imports Message = ErrantVenture.Core.Message

''' <summary>The game room window, for the host and for guests.</summary>
Public Class RoomForm
    Inherits EvForm

    Private ReadOnly _settings As ClientSettings
    Private ReadOnly _games As Games
    Private ReadOnly _ownName As String
    Private ReadOnly _filterWords As List(Of String)
    Private ReadOnly _host As RoomHost
    Private ReadOnly _guest As RoomGuest

    Private ReadOnly _members As ListBox = Look.MakeList("Players in the room")
    Private ReadOnly _chat As RichTextBox = Look.MakeChat()
    Private ReadOnly _entry As TextBox = Look.MakeText("Message", Rules.MaxChatLength)
    Private ReadOnly _gameLabel As Label = Look.MakeLabel("")
    Private ReadOnly _usePassword As CheckBox = Look.MakeCheck("Use a password?")
    Private ReadOnly _password As TextBox = Look.MakeText("Room password", 40)
    Private ReadOnly _choices As New Dictionary(Of String, RadioButton)
    Private ReadOnly _launch As Button
    Private ReadOnly _back As Button
    Private ReadOnly _leave As Button
    Private ReadOnly _remove As Button
    Private ReadOnly _send As Button
    Private _names As New List(Of String)

    Public ReadOnly Property RoomTitle As String
    Public ReadOnly Property RoomId As Integer
    Public ReadOnly Property MaxPlayers As Integer
    <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property HostedAddress As String = "127.0.0.1"
    <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property IsPlaying As Boolean

    Private _game As String

    ''' <summary>Something the lobby server needs to know.</summary>
    Public Event ToLobby(message As Message)

    Public ReadOnly Property IsHost As Boolean
        Get
            Return _host IsNot Nothing
        End Get
    End Property

    ''' <param name="host">Set when this player hosts the room; otherwise Nothing, and the room is joined as a guest.</param>
    Public Sub New(settings As ClientSettings, games As Games, ownName As String, filterWords As List(Of String),
                   roomId As Integer, title As String, game As String, maxPlayers As Integer, host As RoomHost)
        _settings = settings
        _games = games
        _ownName = ownName
        _filterWords = filterWords
        _host = host
        _game = game
        Me.RoomId = roomId
        RoomTitle = title
        Me.MaxPlayers = maxPlayers

        SuspendLayout()
        StartPosition = FormStartPosition.CenterScreen
        ClientSize = New Size(800, 620)
        MinimumSize = New Size(640, 560)
        BackgroundImage = Look.Picture("gameroom.jpg")
        BackgroundImageLayout = ImageLayout.Stretch
        _launch = Look.MakeButton("Launch", AddressOf LaunchClicked)
        _back = Look.MakeButton("Back", AddressOf BackClicked)
        _leave = Look.MakeButton("Leave", AddressOf Close)
        _remove = Look.MakeButton("Remove Player", AddressOf RemoveClicked)
        _send = Look.MakeButton("Send", AddressOf SendClicked)
        _back.Enabled = False
        _remove.Enabled = False
        BuildLayout()
        ResumeLayout(True)

        AddHandler _members.SelectedIndexChanged, Sub(sender, e) UpdateButtons()
        AddHandler _chat.LinkClicked, Sub(sender, e) Look.OpenLink(Me, e.LinkText)

        If IsHost Then
            AddHandler _host.MembersChanged, Sub(names) OnUi(Sub() ShowMembers(names))
            AddHandler _host.ChatReceived, Sub(name, text) OnUi(Sub() ShowChat(name, text))
            ShowMembers(_host.MemberNames())
        Else
            _guest = New RoomGuest()
            AddHandler _guest.MembersChanged, Sub(names) OnUi(Sub() ShowMembers(names))
            AddHandler _guest.ChatReceived, Sub(name, text) OnUi(Sub() ShowChat(name, text))
            AddHandler _guest.LaunchRequested, Sub(code) OnUi(Sub() HostLaunched(code))
            AddHandler _guest.PasswordNeeded, Sub() OnUi(AddressOf AskPassword)
            AddHandler _guest.Ended, Sub(reason) OnUi(Sub() RoomEnded(reason))
        End If
        ShowGame()
    End Sub

    Private Sub BuildLayout()
        Dim side As New FlowLayoutPanel With {
            .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoSize = True,
            .Dock = DockStyle.Fill, .BackColor = Look.Shade, .Padding = New Padding(6)}
        If IsHost Then
            side.Controls.Add(Look.MakeLabel("Game to Play"))
            For Each code In GameCode.All
                Dim wanted = code
                If _games.PathOf(wanted) = "" Then Continue For
                Dim choice As New RadioButton With {
                    .Text = GameCode.DisplayName(wanted), .AutoSize = True, .ForeColor = Look.Green,
                    .BackColor = Color.Transparent, .Checked = wanted = _game}
                AddHandler choice.CheckedChanged, Sub(sender, e) If choice.Checked Then ChooseGame(wanted)
                _choices(wanted) = choice
                side.Controls.Add(choice)
            Next
            _password.Text = _host.Password
            _password.Width = 200
            _usePassword.Checked = _host.Password <> ""
            _password.Enabled = _usePassword.Checked
            AddHandler _usePassword.CheckedChanged, Sub(sender, e) PasswordChanged()
            AddHandler _password.TextChanged, Sub(sender, e) PasswordChanged()
            side.Controls.Add(_usePassword)
            side.Controls.Add(_password)
        Else
            side.Controls.Add(_gameLabel)
        End If
        For Each button In {_launch, _back, _leave}
            button.MinimumSize = New Size(200, 0)
            side.Controls.Add(button)
        Next

        Dim people As New BufferedTable With {.ColumnCount = 1, .RowCount = 2}
        people.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        people.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        people.Controls.Add(_members)
        If IsHost Then people.Controls.Add(_remove)

        Dim entryRow As New BufferedTable With {.ColumnCount = 2, .RowCount = 1, .AutoSize = True}
        entryRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        entryRow.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        entryRow.Controls.Add(_entry, 0, 0)
        entryRow.Controls.Add(_send, 1, 0)

        Dim table As New BufferedTable With {.ColumnCount = 3, .RowCount = 3, .Padding = New Padding(10)}
        table.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 230))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        table.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        table.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        table.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        table.Controls.Add(people, 0, 0)
        table.Controls.Add(side, 2, 0)
        table.Controls.Add(_chat, 0, 1)
        table.SetColumnSpan(_chat, 3)
        table.Controls.Add(entryRow, 0, 2)
        table.SetColumnSpan(entryRow, 3)
        Controls.Add(table)
        AcceptButton = _send
        ActiveControl = _entry
    End Sub

    ' --- Joining ---

    ''' <summary>Guests only: connects to the host's computer.</summary>
    Public Async Function JoinAsync(directions As Message) As Task
        AddLine("Connecting to the host...")
        Try
            Await _guest.JoinAsync(directions)
        Catch ex As Exception When TypeOf ex Is SocketException OrElse TypeOf ex Is IOException OrElse
                                   TypeOf ex Is TimeoutException OrElse TypeOf ex Is AuthenticationException OrElse
                                   TypeOf ex Is InvalidOperationException
            If IsDisposed Then Return
            AddLine("The host can't be reached: " & ex.Message)
            AddLine($"They may be behind a firewall or router that is blocking port {directions.Port}. " &
                    "You can still page the host, and press Launch when they are about to start.")
        End Try
    End Function

    Private Sub AskPassword()
        Dim answer = InputForm.Ask(Me, "The Host requires a password to join this gameroom", 40, True)
        If String.IsNullOrEmpty(answer) Then
            Close()
        Else
            _guest.SendPassword(answer)
        End If
    End Sub

    Private Sub RoomEnded(reason As String)
        If IsPlaying Then
            ' The game itself is still running; keep the window so the player can come back to it.
            AddLine(reason)
            Return
        End If
        MessageBox.Show(Me, reason, "Errant Venture", MessageBoxButtons.OK, MessageBoxIcon.Information)
        Close()
    End Sub

    ' --- Room state ---

    Private Sub ShowMembers(names As List(Of String))
        If _names.Count > 0 AndAlso Not _settings.Mute AndAlso Not IsPlaying Then
            If names.Count > _names.Count Then Look.PlaySound("joingameroom.wav")
            If names.Count < _names.Count Then Look.PlaySound("leavegameroom.wav")
        End If
        _names = names
        Dim selected = TryCast(_members.SelectedItem, String)
        _members.Items.Clear()
        _members.Items.AddRange(names.ToArray())
        If selected IsNot Nothing AndAlso names.Contains(selected) Then _members.SelectedItem = selected
        ShowGame()
        If IsHost Then SendUpdate()
    End Sub

    Private Sub SendUpdate()
        RaiseEvent ToLobby(New Message(MsgType.RoomUpdate) With {
            .Game = _game, .Names = _names, .HasPassword = _host.Password <> ""})
    End Sub

    Private Sub ChooseGame(code As String)
        _game = code
        ShowGame()
        SendUpdate()
    End Sub

    ''' <summary>Guests are told by the lobby when the host picks another game.</summary>
    Public Sub GameChanged(code As String)
        If IsHost OrElse code = _game Then Return
        _game = code
        ShowGame()
    End Sub

    Private Sub PasswordChanged()
        _password.Enabled = _usePassword.Checked
        Dim before = _host.Password <> ""
        _host.Password = If(_usePassword.Checked, _password.Text, "")
        If before <> (_host.Password <> "") Then SendUpdate()
    End Sub

    Private Sub ShowGame()
        Text = $"{Math.Max(1, _names.Count)}/{MaxPlayers} {_game} {RoomTitle}"
        _gameLabel.Text = GameCode.DisplayName(_game)
        _launch.Text = "Launch " & If(_game = GameCode.Bop, "Balance of Power", _game)
        UpdateButtons()
    End Sub

    Private Sub UpdateButtons()
        _launch.Enabled = Not IsPlaying
        _back.Enabled = IsPlaying
        _leave.Enabled = Not IsPlaying
        _send.Enabled = Not IsPlaying
        _remove.Enabled = IsHost AndAlso _members.SelectedItem IsNot Nothing AndAlso
            CStr(_members.SelectedItem) <> _ownName
        For Each choice In _choices.Values
            choice.Enabled = Not IsPlaying
        Next
    End Sub

    Private Sub SetPlaying(value As Boolean)
        IsPlaying = value
        UpdateButtons()
        AnnounceStatus()
    End Sub

    Private Sub AnnounceStatus()
        Dim resting = If(IsHost, PlayerStatus.Hosting, PlayerStatus.Guest)
        RaiseEvent ToLobby(New Message(MsgType.SetStatus) With {.Status = If(IsPlaying, PlayerStatus.Playing, resting)})
    End Sub

    ''' <summary>What the lobby needs in order to list a hosted room; also used after a reconnect.</summary>
    Public Shared Function OpenMessage(host As RoomHost, title As String, game As String, maxPlayers As Integer) As Message
        Return New Message(MsgType.RoomOpen) With {
            .Title = title, .Game = game, .MaxPlayers = maxPlayers, .Port = host.Port,
            .Fingerprint = host.Fingerprint, .HasPassword = host.Password <> ""}
    End Function

    ''' <summary>The lobby connection came back: put this room and status on the list again.</summary>
    Public Sub LobbyReconnected()
        If IsHost Then
            RaiseEvent ToLobby(OpenMessage(_host, RoomTitle, _game, MaxPlayers))
            SendUpdate()
        End If
        AnnounceStatus()
    End Sub

    Public Sub ExpectGuest(name As String, ticket As String)
        _host?.ExpectGuest(name, ticket)
    End Sub

    ' --- Buttons ---

    Private Sub LaunchClicked()
        Dim address = If(IsHost, HostedAddress, _guest.HostAddress)
        Dim problem = _games.Launch(_game, IsHost, address)
        If problem IsNot Nothing Then
            Warn(problem)
            Return
        End If
        If IsHost Then _host.LaunchGame(_game)
        SetPlaying(True)
    End Sub

    Private Sub HostLaunched(code As String)
        If IsPlaying OrElse Not GameCode.IsValid(code) Then Return
        If Not _settings.Mute Then Look.PlaySound("launch.wav")
        _game = code
        ShowGame()
        LaunchClicked()
    End Sub

    Private Sub BackClicked()
        SetPlaying(False)
    End Sub

    Private Sub RemoveClicked()
        Dim name = TryCast(_members.SelectedItem, String)
        If name Is Nothing OrElse name = _ownName Then Return
        If MessageBox.Show(Me, $"Are you sure you want to Boot player {name}?", "Really boot Player?",
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then _host.RemoveGuest(name)
    End Sub

    Private Sub SendClicked()
        If _entry.Text.Trim() = "" Then Return
        If IsHost Then _host.SendChat(_entry.Text) Else _guest.SendChat(_entry.Text)
        _entry.Clear()
    End Sub

    ' --- Chat ---

    Private Sub ShowChat(name As String, text As String)
        If Not _settings.FilterOff Then text = Rules.ApplyFilter(text, _filterWords)
        Look.AddChatLine(_chat, name, If(name = _ownName, Look.Green, Look.Blue), text, Look.Gray)
    End Sub

    Private Sub AddLine(text As String)
        Look.AddChatLine(_chat, Nothing, Look.Gray, text, Look.Amber)
    End Sub

    ' --- Closing ---

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If IsPlaying AndAlso e.CloseReason = CloseReason.UserClosing Then
            e.Cancel = True
            Warn("Press Back first, once you have left the game.")
        End If
        MyBase.OnFormClosing(e)
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        If IsHost Then
            _host.Close()
            RaiseEvent ToLobby(New Message(MsgType.RoomClose))
        Else
            _guest.Leave()
        End If
        RaiseEvent ToLobby(New Message(MsgType.SetStatus) With {.Status = PlayerStatus.Lurking})
        MyBase.OnFormClosed(e)
    End Sub
End Class
