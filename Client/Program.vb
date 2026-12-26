Imports System.IO

Public Module Program
    ''' <summary>Option: --data &lt;folder&gt; keeps settings somewhere else, so two copies can run side by side.</summary>
    <STAThread>
    Public Sub Main(args As String())
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.SetColorMode(SystemColorMode.Dark)

        Dim folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ErrantVenture")
        For i = 0 To args.Length - 2
            If args(i) = "--data" Then folder = Path.GetFullPath(args(i + 1))
        Next

        Using splash As New SplashForm()
            If splash.ShowDialog() <> DialogResult.OK Then Return
        End Using
        Application.Run(New MainForm(ClientSettings.Load(folder)))
    End Sub
End Module
