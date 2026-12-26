Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Serialization

Public Class ClientSettings
    Public Property Hosts As New List(Of String) From {"localhost"}
    Public Property Port As Integer = Rules.DefaultServerPort
    Public Property UserName As String = ""
    ''' <summary>Encrypted by Windows for this user account; useless on another computer.</summary>
    Public Property ProtectedPassword As String = ""
    ''' <summary>A random number that identifies this installation for bans. It replaces the MAC address.</summary>
    Public Property InstallId As String = ""
    ''' <summary>The certificate fingerprint of each server that was trusted, by host:port.</summary>
    Public Property KnownServers As New Dictionary(Of String, String)
    Public Property Mute As Boolean
    Public Property FilterOff As Boolean
    ''' <summary>The address other players should use, when the server sees the wrong one (was OR.dat).</summary>
    Public Property AddressOverride As String = ""
    Public Property RoomPort As Integer = Rules.DefaultRoomPort
    ''' <summary>Game programs chosen by hand, by game code.</summary>
    Public Property GamePaths As New Dictionary(Of String, String)

    Private _file As String

    Public Shared Function Load(folder As String) As ClientSettings
        Dim file = Path.Combine(folder, "client.json")
        Dim result As ClientSettings = Nothing
        Try
            If IO.File.Exists(file) Then result = JsonSerializer.Deserialize(Of ClientSettings)(IO.File.ReadAllText(file))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is JsonException
            MessageBox.Show("Your settings could not be read, so the defaults will be used." & vbCrLf & vbCrLf & ex.Message,
                            "Errant Venture", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
        If result Is Nothing Then result = New ClientSettings()
        result._file = file
        If String.IsNullOrEmpty(result.InstallId) Then result.InstallId = Guid.NewGuid().ToString("N")
        Return result
    End Function

    Public Sub Save()
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(_file))
            File.WriteAllText(_file, JsonSerializer.Serialize(Me, New JsonSerializerOptions With {.WriteIndented = True}))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            MessageBox.Show("Your settings could not be saved: " & ex.Message, "Errant Venture", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub

    <JsonIgnore>
    Public Property Password As String
        Get
            If String.IsNullOrEmpty(ProtectedPassword) Then Return ""
            Try
                Return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(ProtectedPassword), Nothing, DataProtectionScope.CurrentUser))
            Catch ex As Exception When TypeOf ex Is CryptographicException OrElse TypeOf ex Is FormatException
                Return ""
            End Try
        End Get
        Set(value As String)
            If String.IsNullOrEmpty(value) Then
                ProtectedPassword = ""
            Else
                ProtectedPassword = Convert.ToBase64String(ProtectedData.Protect(
                    Encoding.UTF8.GetBytes(value), Nothing, DataProtectionScope.CurrentUser))
            End If
        End Set
    End Property
End Class
