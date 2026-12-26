Imports System.IO

''' <summary>The picture and the terms of service, shown before anything else.</summary>
Public Class SplashForm
    Inherits EvForm

    Public Sub New()
        SuspendLayout()
        Text = "Welcome to the NRSD Errant Venture - Version " & Rules.AppVersion
        ClientSize = New Size(640, 700)
        MinimumSize = New Size(480, 480)
        StartPosition = FormStartPosition.CenterScreen
        Dim picture As New PictureBox With {.Image = Look.Picture("splash.jpg"), .SizeMode = PictureBoxSizeMode.Zoom, .Dock = DockStyle.Fill}
        Dim terms As New TextBox With {
            .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Dock = DockStyle.Fill,
            .BackColor = Look.Back, .ForeColor = Color.White, .BorderStyle = BorderStyle.None, .TabStop = False,
            .Font = New Font("Segoe UI", 10), .Text = Look.TextFile("terms.txt"), .AccessibleName = "Terms of Service"}
        Dim accept = Look.MakeButton("I Agree to abide by the TOS", Sub() DialogResult = DialogResult.OK)
        Dim deny = Look.MakeButton(
            "I want to show I'm a rebel by flaunting the authority of an online gaming community, or in other words I'm a Smurfhead",
            Sub() DialogResult = DialogResult.Cancel)
        For Each button In {accept, deny}
            button.AutoSize = False
            button.Dock = DockStyle.Fill
        Next
        deny.Font = New Font("Segoe UI", 8.25F)

        Dim table As New BufferedTable With {.ColumnCount = 2, .RowCount = 3, .Padding = New Padding(10)}
        table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 45))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 55))
        table.RowStyles.Add(New RowStyle(SizeType.Percent, 50))
        table.RowStyles.Add(New RowStyle(SizeType.Percent, 50))
        table.RowStyles.Add(New RowStyle(SizeType.Absolute, 64))
        table.Controls.Add(picture, 0, 0)
        table.SetColumnSpan(picture, 2)
        table.Controls.Add(terms, 0, 1)
        table.SetColumnSpan(terms, 2)
        table.Controls.Add(accept, 0, 2)
        table.Controls.Add(deny, 1, 2)
        Controls.Add(table)
        ActiveControl = accept
        ResumeLayout(True)
    End Sub
End Class

''' <summary>Asks for one line of text.</summary>
Public Class InputForm
    Inherits EvForm

    Private ReadOnly _box As TextBox

    Private Sub New(prompt As String, maxLength As Integer, password As Boolean)
        SuspendLayout()
        Text = "Errant Venture"
        MakeDialog(420, 130)
        _box = Look.MakeText(prompt, maxLength, password)
        Dim ok = Look.MakeButton("OK", Sub() DialogResult = DialogResult.OK)
        Dim cancel = Look.MakeButton("Cancel", Sub() DialogResult = DialogResult.Cancel)
        Dim table As New BufferedTable With {.ColumnCount = 1, .Padding = New Padding(10)}
        table.Controls.Add(Look.MakeLabel(prompt))
        table.Controls.Add(_box)
        table.Controls.Add(ButtonRow(ok, cancel))
        Controls.Add(table)
        AcceptButton = ok
        CancelButton = cancel
        ResumeLayout(True)
    End Sub

    ''' <summary>Returns Nothing when cancelled.</summary>
    Public Shared Function Ask(owner As IWin32Window, prompt As String, maxLength As Integer, Optional password As Boolean = False) As String
        Using form As New InputForm(prompt, maxLength, password)
            Return If(form.ShowDialog(owner) = DialogResult.OK, form._box.Text, Nothing)
        End Using
    End Function
End Class

Public Class RegisterForm
    Inherits EvForm

    Private ReadOnly _name As TextBox = Look.MakeText("User ID", 24)
    Private ReadOnly _password As TextBox = Look.MakeText("Password", Rules.MaxPasswordLength, True)
    Private ReadOnly _confirm As TextBox = Look.MakeText("Confirm Password", Rules.MaxPasswordLength, True)

    Public ReadOnly Property UserName As String
        Get
            Return _name.Text.Trim()
        End Get
    End Property

    Public ReadOnly Property Password As String
        Get
            Return _password.Text
        End Get
    End Property

    Public Sub New(name As String)
        SuspendLayout()
        Text = "Register"
        MakeDialog(400, 260)
        _name.Text = name
        Dim ok = Look.MakeButton("Register", AddressOf Check)
        Dim cancel = Look.MakeButton("Cancel", Sub() DialogResult = DialogResult.Cancel)
        Dim table As New BufferedTable With {.ColumnCount = 1, .Padding = New Padding(10)}
        table.Controls.Add(Look.MakeLabel("UserID including Club (ie TRA_Stresser)"))
        table.Controls.Add(_name)
        table.Controls.Add(Look.MakeLabel($"Password ({Rules.MinPasswordLength} characters or longer)"))
        table.Controls.Add(_password)
        table.Controls.Add(Look.MakeLabel("Confirm Password"))
        table.Controls.Add(_confirm)
        table.Controls.Add(ButtonRow(ok, cancel))
        Controls.Add(table)
        AcceptButton = ok
        CancelButton = cancel
        ResumeLayout(True)
    End Sub

    Private Sub Check()
        Dim problem = Rules.CheckNewName(UserName)
        If problem Is Nothing AndAlso _password.Text <> _confirm.Text Then problem = "Passwords don't match, try again"
        If problem Is Nothing Then problem = Rules.CheckNewPassword(_password.Text)
        If problem Is Nothing Then
            DialogResult = DialogResult.OK
        Else
            Warn(problem)
        End If
    End Sub
End Class

Public Class ConfigureGameForm
    Inherits EvForm

    Private ReadOnly _title As TextBox = Look.MakeText("Game Name", Rules.MaxTitleLength)
    Private ReadOnly _players As New NumericUpDown With {
        .Minimum = 2, .Maximum = Rules.MaxRoomPlayers, .Value = 4, .Width = 60,
        .BackColor = Look.FieldBack, .ForeColor = Look.Green, .AccessibleName = "Number of Players"}
    Private ReadOnly _password As TextBox = Look.MakeText("Room password", 40)
    Private ReadOnly _choices As New Dictionary(Of String, RadioButton)

    Public ReadOnly Property Title As String
        Get
            Return Rules.CleanText(_title.Text, Rules.MaxTitleLength)
        End Get
    End Property

    Public ReadOnly Property MaxPlayers As Integer
        Get
            Return CInt(_players.Value)
        End Get
    End Property

    Public ReadOnly Property RoomPassword As String
        Get
            Return _password.Text
        End Get
    End Property

    Public ReadOnly Property Game As String
        Get
            Return _choices.First(Function(c) c.Value.Checked).Key
        End Get
    End Property

    Public Sub New(installed As List(Of String))
        SuspendLayout()
        Text = "Configure Game"
        MakeDialog(420, 330)
        BackgroundImage = Look.Picture("configure.jpg")
        BackgroundImageLayout = ImageLayout.Stretch
        Dim table As New BufferedTable With {.ColumnCount = 1, .Padding = New Padding(10), .BackColor = Look.Shade}
        table.Controls.Add(Look.MakeLabel("Number of Players"))
        table.Controls.Add(_players)
        table.Controls.Add(Look.MakeLabel("Game Name"))
        table.Controls.Add(_title)
        table.Controls.Add(Look.MakeLabel("Room password (leave empty for an open room)"))
        table.Controls.Add(_password)
        table.Controls.Add(Look.MakeLabel("Game To Play"))
        For Each code In installed
            Dim choice As New RadioButton With {
                .Text = GameCode.DisplayName(code), .AutoSize = True, .ForeColor = Look.Green,
                .BackColor = Color.Transparent, .Checked = _choices.Count = 0}
            _choices(code) = choice
            table.Controls.Add(choice)
        Next
        Dim ok = Look.MakeButton("OK", AddressOf Check)
        Dim cancel = Look.MakeButton("Cancel", Sub() DialogResult = DialogResult.Cancel)
        table.Controls.Add(ButtonRow(ok, cancel))
        Controls.Add(table)
        AcceptButton = ok
        CancelButton = cancel
        ActiveControl = _title
        ResumeLayout(True)
    End Sub

    Private Sub Check()
        If Title = "" Then
            Warn("Enter a Game Name")
        Else
            DialogResult = DialogResult.OK
        End If
    End Sub
End Class

Public Class BannedForm
    Inherits EvForm

    Public ReadOnly Property SelectedName As String
        Get
            Return If(_list.SelectedIndex < 0, Nothing, _bans(_list.SelectedIndex).Name)
        End Get
    End Property

    Private ReadOnly _list As ListBox = Look.MakeList("Banned Users")
    Private ReadOnly _bans As List(Of BanInfo)

    Public Sub New(bans As List(Of BanInfo))
        _bans = bans
        SuspendLayout()
        Text = "Banned Users"
        ClientSize = New Size(700, 320)
        MinimumSize = New Size(400, 240)
        MinimizeBox = False
        For Each ban In bans
            _list.Items.Add($"{ban.Name}   Reason: {ban.Reason}   ({ban.BannedBy}, {ban.BannedAt.ToLocalTime():yyyy-MM-dd})")
        Next
        Dim unban = Look.MakeButton("User Has Turned From the Dark Side", Sub() DialogResult = DialogResult.OK)
        unban.Enabled = False
        AddHandler _list.SelectedIndexChanged, Sub(sender, e) unban.Enabled = _list.SelectedIndex >= 0
        Dim close = Look.MakeButton("Close", Sub() DialogResult = DialogResult.Cancel)
        Dim table As New BufferedTable With {.ColumnCount = 1, .RowCount = 2, .Padding = New Padding(10)}
        table.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        table.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        table.Controls.Add(_list)
        table.Controls.Add(ButtonRow(unban, close))
        Controls.Add(table)
        CancelButton = close
        ResumeLayout(True)
    End Sub
End Class

Public Class SettingsForm
    Inherits EvForm

    Private ReadOnly _settings As ClientSettings
    Private ReadOnly _paths As New Dictionary(Of String, TextBox)
    Private ReadOnly _address As TextBox = Look.MakeText("Public address", 253)
    Private ReadOnly _port As New NumericUpDown With {
        .Minimum = 1, .Maximum = 65535, .Width = 90, .BackColor = Look.FieldBack, .ForeColor = Look.Green, .AccessibleName = "Game room port"}

    Public Sub New(settings As ClientSettings)
        _settings = settings
        SuspendLayout()
        Text = "Settings"
        MakeDialog(620, 330)
        Dim table As New BufferedTable With {.ColumnCount = 3, .Padding = New Padding(10)}
        table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Dim row = 0
        For Each code In GameCode.All
            Dim game = code
            Dim box = Look.MakeText(GameCode.DisplayName(game) & " program", 260)
            Dim chosen As String = Nothing
            settings.GamePaths.TryGetValue(game, chosen)
            Dim found = Games.FindInRegistry(game)
            box.Text = If(chosen, "")
            box.PlaceholderText = If(found = "", "Not found - use Browse", found)
            _paths(game) = box
            table.Controls.Add(Look.MakeLabel(GameCode.DisplayName(game)), 0, row)
            table.Controls.Add(box, 1, row)
            table.Controls.Add(Look.MakeButton("Browse...", Sub() Browse(box)), 2, row)
            row += 1
        Next
        table.Controls.Add(Look.MakeLabel("Game room port"), 0, row)
        table.Controls.Add(_port, 1, row)
        table.Controls.Add(Look.MakeLabel("Public address"), 0, row + 1)
        table.Controls.Add(_address, 1, row + 1)
        _address.PlaceholderText = "Automatic"
        Dim help = Look.MakeLabel("To host games, forward the game room port (TCP) to this computer in your router. Fill in the public address only if other players are given the wrong one. It is used from the next time you connect.")
        help.ForeColor = Look.Gray
        help.Font = New Font("Segoe UI", 9)
        help.MaximumSize = New Size(590, 0)
        table.Controls.Add(help, 0, row + 2)
        table.SetColumnSpan(help, 3)
        Dim ok = Look.MakeButton("OK", AddressOf Check)
        Dim cancel = Look.MakeButton("Cancel", Sub() DialogResult = DialogResult.Cancel)
        Dim buttons = ButtonRow(ok, cancel)
        table.Controls.Add(buttons, 0, row + 3)
        table.SetColumnSpan(buttons, 3)
        Controls.Add(table)
        _port.Value = settings.RoomPort
        _address.Text = settings.AddressOverride
        AcceptButton = ok
        CancelButton = cancel
        ResumeLayout(True)
    End Sub

    Private Sub Browse(box As TextBox)
        Using dialog As New OpenFileDialog With {.Filter = "Programs (*.exe)|*.exe", .Title = "Choose the game's program"}
            If dialog.ShowDialog(Me) = DialogResult.OK Then box.Text = dialog.FileName
        End Using
    End Sub

    Private Sub Check()
        Dim address = _address.Text.Trim()
        If address <> "" AndAlso Not Rules.IsSafeAddress(address) Then
            Warn("The public address must be an IP address or a host name.")
            Return
        End If
        For Each item In _paths
            Dim path = item.Value.Text.Trim()
            If path <> "" AndAlso (Not File.Exists(path) OrElse Not path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) Then
                Warn("This program does not exist: " & path)
                Return
            End If
        Next
        For Each item In _paths
            Dim path = item.Value.Text.Trim()
            If path = "" Then _settings.GamePaths.Remove(item.Key) Else _settings.GamePaths(item.Key) = path
        Next
        _settings.AddressOverride = address
        _settings.RoomPort = CInt(_port.Value)
        _settings.Save()
        DialogResult = DialogResult.OK
    End Sub
End Class

''' <summary>A private conversation with one player (the original's paging system).</summary>
Public Class PageForm
    Inherits EvForm

    Private ReadOnly _chat As RichTextBox = Look.MakeChat()
    Private ReadOnly _entry As TextBox = Look.MakeText("Reply", Rules.MaxChatLength)

    Public Event SendPage(target As String, text As String)

    Public ReadOnly Property Peer As String

    Public Sub New(peer As String)
        Me.Peer = peer
        SuspendLayout()
        Text = "Paging " & peer
        ClientSize = New Size(440, 260)
        MinimumSize = New Size(300, 200)
        StartPosition = FormStartPosition.WindowsDefaultLocation
        Dim send = Look.MakeButton("Send", AddressOf SendEntry)
        Dim table As New BufferedTable With {.ColumnCount = 2, .RowCount = 2, .Padding = New Padding(8)}
        table.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        table.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        table.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        table.Controls.Add(_chat, 0, 0)
        table.SetColumnSpan(_chat, 2)
        table.Controls.Add(_entry, 0, 1)
        table.Controls.Add(send, 1, 1)
        Controls.Add(table)
        AcceptButton = send
        ActiveControl = _entry
        ResumeLayout(True)
        AddHandler _chat.LinkClicked, Sub(sender, e) Look.OpenLink(Me, e.LinkText)
    End Sub

    Private Sub SendEntry()
        If _entry.Text.Trim() = "" Then Return
        RaiseEvent SendPage(Peer, _entry.Text)
        _entry.Clear()
    End Sub

    Public Sub ShowLine(name As String, own As Boolean, text As String)
        Look.AddChatLine(_chat, name, If(own, Look.Green, Look.Blue), text, Look.Gray)
    End Sub
End Class
