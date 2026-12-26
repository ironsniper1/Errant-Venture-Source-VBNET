Imports System.IO
Imports System.Net.Sockets
Imports System.Security.Cryptography

Public Class ServerForm
    Inherits Form

    Private ReadOnly _store As DataStore
    Private ReadOnly _server As LobbyServer

    Private ReadOnly _status As New Label With {.AutoSize = True, .Font = New Font("Segoe UI", 11, FontStyle.Bold), .Margin = New Padding(3, 3, 3, 6)}
    Private ReadOnly _fingerprint As New TextBox With {.ReadOnly = True, .Dock = DockStyle.Fill, .Font = New Font("Consolas", 9), .AccessibleName = "Server fingerprint"}
    Private ReadOnly _port As New NumericUpDown With {.Minimum = 1, .Maximum = 65535, .Width = 80, .AccessibleName = "Port"}
    Private ReadOnly _players As ListView = MakeList("Players online", "Player", "Status", "Rank", "Delay")
    Private ReadOnly _rooms As ListView = MakeList("Game rooms", "Game room", "Game", "Players", "Host")
    Private ReadOnly _accounts As ListView = MakeList("Accounts", "User ID", "Rank", "Registered")
    Private ReadOnly _log As New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Dock = DockStyle.Fill, .BackColor = SystemColors.Window, .AccessibleName = "Log"}
    Private ReadOnly _tabs As New TabControl With {.Dock = DockStyle.Fill}
    Private _refreshPending As Integer

    Public Sub New(store As DataStore)
        _store = store
        _server = New LobbyServer(store)
        SuspendLayout()
        AutoScaleDimensions = New SizeF(96, 96)
        AutoScaleMode = AutoScaleMode.Dpi
        Font = New Font("Segoe UI", 9)
        Text = "Errant Venture Server - Version " & Rules.AppVersion
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        ClientSize = New Size(900, 620)
        MinimumSize = New Size(700, 480)
        StartPosition = FormStartPosition.CenterScreen
        BuildLayout()
        ResumeLayout(True)
        AddHandler _server.Logged, AddressOf OnLogged
        AddHandler _server.StateChanged, AddressOf OnStateChanged
    End Sub

    Private Shared Function MakeList(name As String, ParamArray columns As String()) As ListView
        Dim list As New ListView With {
            .View = View.Details, .FullRowSelect = True, .MultiSelect = False, .HideSelection = False,
            .Dock = DockStyle.Fill, .AccessibleName = name}
        For Each column In columns
            list.Columns.Add(column, If(list.Columns.Count = 0, 160, 80))
        Next
        Return list
    End Function

    Private Shared Function MakeButton(text As String, action As Action) As Button
        Dim button As New Button With {.Text = text, .AutoSize = True, .Padding = New Padding(6, 2, 6, 2)}
        AddHandler button.Click, Sub(sender, e) action()
        Return button
    End Function

    Private Shared Function MakeCaption(text As String) As Label
        Return New Label With {.Text = text, .AutoSize = True, .Anchor = AnchorStyles.Left, .Margin = New Padding(3, 6, 3, 3)}
    End Function

    Private Sub BuildLayout()
        Dim top As New TableLayoutPanel With {.Dock = DockStyle.Fill, .AutoSize = True, .ColumnCount = 5}
        top.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        top.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        For i = 1 To 3
            top.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Next
        top.Controls.Add(_status, 0, 0)
        top.SetColumnSpan(_status, 2)
        top.Controls.Add(MakeCaption("Port"), 2, 0)
        top.Controls.Add(_port, 3, 0)
        top.Controls.Add(MakeButton("Change port", AddressOf ChangePort), 4, 0)
        top.Controls.Add(MakeCaption("Fingerprint"), 0, 1)
        top.Controls.Add(_fingerprint, 1, 1)
        top.SetColumnSpan(_fingerprint, 3)
        top.Controls.Add(MakeButton("Copy", Sub() Clipboard.SetText(_fingerprint.Text)), 4, 1)

        Dim lobby As New TabPage("Lobby") With {.Padding = New Padding(6)}
        Dim split As New SplitContainer With {.Dock = DockStyle.Fill, .Width = 800}
        split.Panel1.Controls.Add(_players)
        split.Panel2.Controls.Add(_rooms)
        split.SplitterDistance = 400
        lobby.Controls.Add(split)
        Dim lobbyButtons As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .AutoSize = True}
        lobbyButtons.Controls.Add(MakeButton("Remove from lobby", AddressOf KickSelected))
        lobby.Controls.Add(lobbyButtons)

        Dim accounts As New TabPage("Accounts") With {.Padding = New Padding(6)}
        accounts.Controls.Add(_accounts)
        Dim accountButtons As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .AutoSize = True}
        For Each rank In [Enum].GetValues(Of Role)()
            Dim wanted = rank
            accountButtons.Controls.Add(MakeButton("Make " & wanted.ToString(), Sub() SetSelectedRole(wanted)))
        Next
        accountButtons.Controls.Add(MakeButton("Reset password", AddressOf ResetSelectedPassword))
        accountButtons.Controls.Add(MakeButton("Import from old server...", AddressOf ImportOld))
        accounts.Controls.Add(accountButtons)

        Dim filter As New TabPage("Language filter") With {.Padding = New Padding(12)}
        Dim filterPanel As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False}
        filterPanel.Controls.Add(New Label With {
            .AutoSize = True, .MaximumSize = New Size(700, 0), .Margin = New Padding(3, 3, 3, 10),
            .Text = "Words listed in the filter file show up as ""Smurf"" for everyone who has the filter on. Put one word on each line. Players get the new list the next time they connect."})
        filterPanel.Controls.Add(MakeButton("Edit filter file", Sub() Process.Start(New ProcessStartInfo("notepad.exe", """" & _store.PathOf("filter.txt") & """"))))
        filterPanel.Controls.Add(MakeButton("Reload filter file",
            Sub()
                _store.ReloadFilter()
                OnLogged($"Filter reloaded: {_store.FilterWords().Count} words")
            End Sub))
        filter.Controls.Add(filterPanel)

        _tabs.TabPages.AddRange({lobby, accounts, filter})

        Dim logGroup As New GroupBox With {.Text = "Log", .Dock = DockStyle.Fill}
        logGroup.Controls.Add(_log)

        Dim main As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(8), .ColumnCount = 1, .RowCount = 3}
        main.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        main.RowStyles.Add(New RowStyle(SizeType.Percent, 65))
        main.RowStyles.Add(New RowStyle(SizeType.Percent, 35))
        main.Controls.Add(top, 0, 0)
        main.Controls.Add(_tabs, 0, 1)
        main.Controls.Add(logGroup, 0, 2)
        Controls.Add(main)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _port.Value = _store.Settings.Port
        StartServer()
        RefreshLists()
    End Sub

    Private Sub StartServer()
        Try
            _server.Start(_store.Settings.Port)
            _status.Text = $"Running on port {_server.Port}"
            _status.ForeColor = Color.DarkGreen
            _fingerprint.Text = Tls.Readable(_server.Fingerprint)
        Catch ex As Exception When TypeOf ex Is SocketException OrElse TypeOf ex Is CryptographicException OrElse TypeOf ex Is IOException
            _status.Text = $"Not running: port {_store.Settings.Port} could not be opened"
            _status.ForeColor = Color.Firebrick
            OnLogged(ex.Message)
        End Try
    End Sub

    Private Sub ChangePort()
        Dim wanted = CInt(_port.Value)
        If MessageBox.Show(Me, $"Restart the server on port {wanted}? Everyone online will be disconnected.", Text,
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        _server.Stop()
        _store.Settings.Port = wanted
        _store.SaveSettings()
        StartServer()
    End Sub

    Private Shared Function SelectedName(list As ListView) As String
        Return If(list.SelectedItems.Count = 0, Nothing, list.SelectedItems(0).Text)
    End Function

    Private Sub KickSelected()
        Dim name = SelectedName(_players)
        If name IsNot Nothing Then _server.OperatorKick(name)
    End Sub

    Private Sub SetSelectedRole(rank As Role)
        Dim name = SelectedName(_accounts)
        If name Is Nothing Then
            MessageBox.Show(Me, "Select an account first.", Text)
            Return
        End If
        _server.OperatorSetRole(name, rank)
    End Sub

    Private Sub ResetSelectedPassword()
        Dim name = SelectedName(_accounts)
        If name Is Nothing Then
            MessageBox.Show(Me, "Select an account first.", Text)
            Return
        End If
        If MessageBox.Show(Me, $"Give {name} a new temporary password? The old one will stop working.", Text,
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        Dim temporary = Convert.ToHexString(RandomNumberGenerator.GetBytes(6))
        _store.SetPassword(name, PasswordHash.Create(temporary))
        Clipboard.SetText(temporary)
        MessageBox.Show(Me, $"New password for {name}: {temporary}" & vbCrLf & vbCrLf & "It has been copied to the clipboard.", Text)
    End Sub

    Private Async Sub ImportOld()
        Dim folder As String
        Using dialog As New FolderBrowserDialog With {
            .Description = "Choose the old server's folder (the one with pwdfile.dat)", .UseDescriptionForTitle = True}
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            folder = dialog.SelectedPath
        End Using
        UseWaitCursor = True
        Try
            Dim summary = Await Task.Run(Function() _store.ImportLegacy(folder))
            OnLogged(summary)
            MessageBox.Show(Me, summary & vbCrLf & vbCrLf &
                "The old folder still holds passwords as readable text, in pwdfile.dat and in the EVerrorlog files. Delete those once you no longer need them.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            MessageBox.Show(Me, "The import failed: " & ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            UseWaitCursor = False
        End Try
        RefreshLists()
    End Sub

    Private Sub OnLogged(line As String)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        If InvokeRequired Then
            Try
                BeginInvoke(Sub() OnLogged(line))
            Catch ex As InvalidOperationException
                ' The window closed in the meantime.
            End Try
            Return
        End If
        Dim now = Date.Now
        If _log.TextLength > 200000 Then _log.Text = _log.Text.Substring(100000)
        _log.AppendText($"{now:HH:mm:ss}  {line}{vbCrLf}")
        Try
            Dim folder = _store.PathOf("logs")
            Directory.CreateDirectory(folder)
            File.AppendAllText(Path.Combine(folder, $"{now:yyyy-MM-dd}.log"), $"{now:yyyy-MM-dd HH:mm:ss}  {line}{vbCrLf}")
        Catch ex As IOException
            ' A full or locked disk must not stop the lobby.
        End Try
    End Sub

    Private Sub OnStateChanged()
        If IsDisposed OrElse Not IsHandleCreated Then Return
        ' Many changes can arrive together; one refresh covers them all.
        If Threading.Interlocked.Exchange(_refreshPending, 1) = 1 Then Return
        Try
            BeginInvoke(
                Sub()
                    Threading.Interlocked.Exchange(_refreshPending, 0)
                    RefreshLists()
                End Sub)
        Catch ex As InvalidOperationException
        End Try
    End Sub

    Private Sub RefreshLists()
        Fill(_players, _server.SnapshotPlayers().Select(
            Function(p) {p.Name, p.Status, p.Role, If(p.Latency < 0, "", p.Latency.ToString() & " ms")}))
        Fill(_rooms, _server.SnapshotRooms().Select(
            Function(r) {r.Title, r.Game, $"{r.Members.Count}/{r.MaxPlayers}", r.Host}))
        Fill(_accounts, _store.AccountList().Select(
            Function(a) {a.Name, a.Role, a.Created.ToLocalTime().ToString("yyyy-MM-dd")}))
    End Sub

    Private Shared Sub Fill(list As ListView, rows As IEnumerable(Of String()))
        Dim selected = SelectedName(list)
        list.BeginUpdate()
        list.Items.Clear()
        For Each row In rows
            Dim item As New ListViewItem(row)
            list.Items.Add(item)
            If row(0) = selected Then item.Selected = True
        Next
        list.EndUpdate()
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _server.Stop()
        MyBase.OnFormClosed(e)
    End Sub
End Class
