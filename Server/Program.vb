Imports System.IO

Public Module Program
    ''' <summary>Options: --data &lt;folder&gt; and --port &lt;number&gt;.</summary>
    <STAThread>
    Public Sub Main(args As String())
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)

        Dim folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ErrantVenture", "Server")
        Dim port = 0
        For i = 0 To args.Length - 2
            If args(i) = "--data" Then folder = Path.GetFullPath(args(i + 1))
            If args(i) = "--port" Then Integer.TryParse(args(i + 1), port)
        Next

        Try
            Dim store As New DataStore(folder)
            If Rules.IsValidPort(port) Then store.Settings.Port = port
            Application.Run(New ServerForm(store))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Text.Json.JsonException
            MessageBox.Show("The server's data could not be read from " & folder & "." & vbCrLf & vbCrLf & ex.Message,
                            "Errant Venture Server", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub
End Module
