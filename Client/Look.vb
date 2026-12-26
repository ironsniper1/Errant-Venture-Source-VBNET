Imports System.IO
Imports System.Media
Imports System.Reflection

''' <summary>The black, green and red look of the original, plus its pictures and sounds.</summary>
Public Module Look
    Public ReadOnly Back As Color = Color.Black
    Public ReadOnly FieldBack As Color = Color.FromArgb(&H15, &H15, &H15)
    ''' <summary>Darkens a picture behind text without hiding it.</summary>
    Public ReadOnly Shade As Color = Color.FromArgb(170, 0, 0, 0)
    Public ReadOnly Green As Color = Color.FromArgb(&H23, &HFF, &H11)
    Public ReadOnly Red As Color = Color.FromArgb(&HFF, &H40, &H40)
    Public ReadOnly Gray As Color = Color.FromArgb(&HC0, &HC0, &HC0)
    Public ReadOnly Blue As Color = Color.FromArgb(&H7A, &HA2, &HFF)
    Public ReadOnly Amber As Color = Color.FromArgb(&HE0, &HA0, &H50)

    Private ReadOnly Sounds As New Dictionary(Of String, SoundPlayer)

    Private Function Resource(name As String) As Stream
        Return Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
    End Function

    Public Function Picture(name As String) As Image
        ' The stream has to stay open for as long as the picture is used.
        Return Image.FromStream(Resource(name))
    End Function

    Public Function TextFile(name As String) As String
        Using reader As New StreamReader(Resource(name))
            Return reader.ReadToEnd().ReplaceLineEndings(vbCrLf)
        End Using
    End Function

    Public Sub PlaySound(name As String)
        Dim player As SoundPlayer = Nothing
        If Not Sounds.TryGetValue(name, player) Then
            player = New SoundPlayer(Resource(name))
            Sounds(name) = player
        End If
        Try
            player.Play()
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IOException
            ' No sound device, or a file Windows cannot play.
        End Try
    End Sub

    Public Function MakeLabel(text As String) As Label
        Return New Label With {
            .Text = text, .AutoSize = True, .ForeColor = Red, .BackColor = Color.Transparent,
            .Anchor = AnchorStyles.Left, .Margin = New Padding(3, 6, 3, 3)}
    End Function

    Public Function MakeText(name As String, maxLength As Integer, Optional password As Boolean = False) As TextBox
        Return New TextBox With {
            .BackColor = FieldBack, .ForeColor = Green, .BorderStyle = BorderStyle.FixedSingle,
            .MaxLength = maxLength, .UseSystemPasswordChar = password, .AccessibleName = name,
            .Anchor = AnchorStyles.Left Or AnchorStyles.Right}
    End Function

    Public Function MakeList(name As String) As ListBox
        Return New ListBox With {
            .BackColor = FieldBack, .ForeColor = Green, .BorderStyle = BorderStyle.FixedSingle,
            .IntegralHeight = False, .Dock = DockStyle.Fill, .AccessibleName = name}
    End Function

    Public Function MakeCheck(text As String) As CheckBox
        Return New CheckBox With {.Text = text, .AutoSize = True, .ForeColor = Red, .BackColor = Color.Transparent}
    End Function

    Public Function MakeButton(text As String, action As Action) As Button
        Dim button As New ReadableButton With {
            .Text = text, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Padding = New Padding(8, 3, 8, 3), .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(&H28, &H28, &H30), .ForeColor = Color.White}
        button.FlatAppearance.BorderColor = Color.FromArgb(&H60, &H60, &H70)
        AddHandler button.Click, Sub(sender, e) action()
        Return button
    End Function

    Public Function MakeChat() As RichTextBox
        Return New RichTextBox With {
            .ReadOnly = True, .BackColor = Back, .ForeColor = Gray, .BorderStyle = BorderStyle.FixedSingle,
            .DetectUrls = True, .Dock = DockStyle.Fill, .AccessibleName = "Chat", .HideSelection = False}
    End Function

    ''' <summary>Adds one line: a coloured name (optional) followed by plain text.</summary>
    Public Sub AddChatLine(box As RichTextBox, name As String, nameColor As Color, text As String, textColor As Color)
        If box.TextLength > 64000 Then
            box.ReadOnly = False
            box.Select(0, box.GetFirstCharIndexFromLine(box.GetLineFromCharIndex(16000)))
            box.SelectedText = ""
            box.ReadOnly = True
        End If
        box.Select(box.TextLength, 0)
        If Not String.IsNullOrEmpty(name) Then
            box.SelectionColor = nameColor
            box.SelectionFont = New Font(box.Font, FontStyle.Bold)
            box.AppendText(name & " - ")
        End If
        box.Select(box.TextLength, 0)
        box.SelectionColor = textColor
        box.SelectionFont = box.Font
        box.AppendText(text & vbLf)
        box.ScrollToCaret()
    End Sub

    ''' <summary>Opens web links only. Chat text comes from strangers, so nothing else may be started.</summary>
    Public Sub OpenLink(owner As IWin32Window, link As String)
        Dim address As Uri = Nothing
        If Not Uri.TryCreate(link, UriKind.Absolute, address) OrElse
           (address.Scheme <> Uri.UriSchemeHttp AndAlso address.Scheme <> Uri.UriSchemeHttps) Then Return
        If MessageBox.Show(owner, "Open this link in your browser?" & vbCrLf & vbCrLf & address.AbsoluteUri,
                           "Errant Venture", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        Process.Start(New ProcessStartInfo(address.AbsoluteUri) With {.UseShellExecute = True})
    End Sub
End Module

''' <summary>Windows draws disabled text almost black, which can't be read on these dark buttons.</summary>
Public Class ReadableButton
    Inherits Button

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        If Enabled Then Return
        Dim inside = Rectangle.Inflate(ClientRectangle, -2, -2)
        Using brush As New SolidBrush(BackColor)
            e.Graphics.FillRectangle(brush, inside)
        End Using
        TextRenderer.DrawText(e.Graphics, Text, Font, inside, Color.FromArgb(&H90, &H90, &H98),
                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
    End Sub
End Class

''' <summary>Common setup for every window.</summary>
Public Class EvForm
    Inherits Form

    Public Sub New()
        AutoScaleDimensions = New SizeF(96, 96)
        AutoScaleMode = AutoScaleMode.Dpi
        Font = New Font("Segoe UI", 10, FontStyle.Bold)
        BackColor = Look.Back
        ForeColor = Look.Gray
        DoubleBuffered = True
        StartPosition = FormStartPosition.CenterParent
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)
    End Sub

    ''' <summary>Runs something on the window's own thread; does nothing once the window is gone.</summary>
    Protected Sub OnUi(action As Action)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(action)
        Catch ex As InvalidOperationException
        End Try
    End Sub

    Protected Sub MakeDialog(width As Integer, height As Integer)
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = False
        ClientSize = New Size(width, height)
    End Sub

    Protected Sub Warn(text As String)
        MessageBox.Show(Me, text, "Errant Venture", MessageBoxButtons.OK, MessageBoxIcon.Warning)
    End Sub

    ''' <summary>Transparent panels flicker over a picture unless they are double buffered.</summary>
    Protected Class BufferedTable
        Inherits TableLayoutPanel
        Public Sub New()
            DoubleBuffered = True
            Dock = DockStyle.Fill
            BackColor = Color.Transparent
        End Sub
    End Class

    Protected Shared Function ButtonRow(ParamArray buttons As Control()) As FlowLayoutPanel
        Dim row As New FlowLayoutPanel With {.AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(0)}
        row.Controls.AddRange(buttons)
        Return row
    End Function
End Class
