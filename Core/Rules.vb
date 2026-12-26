Imports System.Net
Imports System.Text.RegularExpressions

''' <summary>Limits and validation shared by the client and the server.</summary>
Public NotInheritable Class Rules
    Private Sub New()
    End Sub

    Public Const AppVersion = "11.0"
    Public Const DefaultServerPort = 2020
    Public Const DefaultRoomPort = 2304
    Public Const MinPasswordLength = 8
    Public Const MaxPasswordLength = 128
    Public Const MaxChatLength = 300
    Public Const MaxTitleLength = 30
    Public Const MaxRoomPlayers = 8

    Private Shared ReadOnly NamePattern As New Regex("^[A-Za-z0-9_\-\.\[\]]( ?[A-Za-z0-9_\-\.\[\]]){2,23}\z")

    ''' <summary>Returns Nothing when the name is fine, otherwise the reason it is not.</summary>
    Public Shared Function CheckNewName(name As String) As String
        If name Is Nothing OrElse name.Length > 24 OrElse Not NamePattern.IsMatch(name) Then
            Return "User IDs must be 3 to 24 letters, digits, spaces or _ - . [ ]"
        End If
        Return Nothing
    End Function

    Public Shared Function CheckNewPassword(password As String) As String
        If password Is Nothing OrElse password.Length < MinPasswordLength Then
            Return $"Passwords must be {MinPasswordLength} characters or longer"
        End If
        If password.Length > MaxPasswordLength Then
            Return $"Passwords can be at most {MaxPasswordLength} characters"
        End If
        Return Nothing
    End Function

    ''' <summary>
    ''' Accepts only an IP address or a plain host name. Addresses end up on a game's command line,
    ''' so quotes, spaces and slashes must never get through.
    ''' </summary>
    Public Shared Function IsSafeAddress(address As String) As Boolean
        If String.IsNullOrEmpty(address) OrElse address.Length > 253 Then Return False
        Dim ip As IPAddress = Nothing
        If IPAddress.TryParse(address, ip) Then Return Regex.IsMatch(address, "^[0-9A-Fa-f:\.]+\z")
        Return Regex.IsMatch(address, "^[A-Za-z0-9]([A-Za-z0-9\-]*[A-Za-z0-9])?(\.[A-Za-z0-9]([A-Za-z0-9\-]*[A-Za-z0-9])?)*\z")
    End Function

    Public Shared Function IsValidPort(port As Integer) As Boolean
        Return port >= 1 AndAlso port <= 65535
    End Function

    ''' <summary>Strips control characters, trims, and cuts to a maximum length.</summary>
    Public Shared Function CleanText(text As String, maxLength As Integer) As String
        If text Is Nothing Then Return ""
        Dim cleaned = Regex.Replace(text, "[\p{Cc}\p{Zl}\p{Zp}\u202A-\u202E\u2066-\u2069]+", " ").Trim()
        If cleaned.Length > maxLength Then cleaned = cleaned.Substring(0, maxLength)
        Return cleaned
    End Function

    ''' <summary>The language filter: replaces each listed word with "Smurf", as the original did.</summary>
    Public Shared Function ApplyFilter(text As String, words As IEnumerable(Of String)) As String
        If text Is Nothing OrElse words Is Nothing Then Return text
        For Each word In words
            If Not String.IsNullOrWhiteSpace(word) Then
                text = text.Replace(word.Trim(), "Smurf", StringComparison.OrdinalIgnoreCase)
            End If
        Next
        Return text
    End Function

    Public Shared Function ParseRole(value As String) As Role
        Dim result As Role
        If [Enum].TryParse(value, True, result) AndAlso [Enum].IsDefined(result) Then Return result
        Return Role.User
    End Function
End Class
