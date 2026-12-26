Imports System.ComponentModel
Imports System.IO
Imports System.Security
Imports Microsoft.Win32

''' <summary>Finds and starts the X-Wing games.</summary>
Public Class Games
    Private ReadOnly _settings As ClientSettings

    Public Sub New(settings As ClientSettings)
        _settings = settings
    End Sub

    ''' <summary>The program for a game, or an empty string when it is not installed.</summary>
    Public Function PathOf(game As String) As String
        Dim chosen As String = Nothing
        If _settings.GamePaths.TryGetValue(game, chosen) AndAlso File.Exists(chosen) Then Return chosen
        Return FindInRegistry(game)
    End Function

    Public Shared Function FindInRegistry(game As String) As String
        Dim key As String
        Select Case game
            Case GameCode.Xvt : key = "SOFTWARE\LucasArts Entertainment Company\X-Wing vs. TIE Fighter\1.0"
            Case GameCode.Bop : key = "SOFTWARE\LucasArts Entertainment Company\X-Wing vs. TIE Fighter\2.0"
            Case GameCode.Xwa : key = "SOFTWARE\LucasArts Entertainment Company LLC\X-Wing Alliance\v1.0"
            Case Else : Return ""
        End Select
        Try
            ' These are 32-bit games, so 64-bit Windows keeps their settings in the 32-bit registry.
            Using root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)
                Using opened = root.OpenSubKey(key)
                    Dim found = TryCast(opened?.GetValue("Executable"), String)
                    If found IsNot Nothing AndAlso File.Exists(found) Then Return found
                End Using
            End Using
        Catch ex As Exception When TypeOf ex Is SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
        End Try
        Return ""
    End Function

    Public Shared Function HostArguments(game As String, address As String) As String
        Dim result = $"ishost /""a={address}"" /""n=host"""
        If game <> GameCode.Xvt Then result &= " /""skipintro"""
        Return result
    End Function

    Public Shared Function GuestArguments(game As String, address As String) As String
        Dim result = $"isclient /""a={address}"" /""n=client"""
        If game = GameCode.Xwa Then result &= " /""skipintro"""
        Return result
    End Function

    ''' <summary>Returns Nothing when the game started, otherwise what went wrong.</summary>
    Public Function Launch(game As String, asHost As Boolean, address As String) As String
        Dim program = PathOf(game)
        If program = "" Then Return GameCode.DisplayName(game) & " was not found on this computer. You can choose its location in Settings."
        If Not Rules.IsSafeAddress(address) Then Return "The address to connect to is not valid."
        Try
            Process.Start(New ProcessStartInfo(program) With {
                .Arguments = If(asHost, HostArguments(game, address), GuestArguments(game, address)),
                .WorkingDirectory = Path.GetDirectoryName(program),
                .UseShellExecute = True})
            Return Nothing
        Catch ex As Exception When TypeOf ex Is Win32Exception OrElse TypeOf ex Is IOException
            Return "The game could not be started: " & ex.Message
        End Try
    End Function
End Class
