Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json

''' <summary>One-way password hashes (PBKDF2). The original kept passwords as readable text.</summary>
Public Class PasswordHash
    Private Const CurrentIterations = 210000

    Public Property Salt As Byte()
    Public Property Hash As Byte()
    Public Property Iterations As Integer

    Public Shared Function Create(password As String) As PasswordHash
        Dim salt = RandomNumberGenerator.GetBytes(16)
        Return New PasswordHash With {
            .Salt = salt,
            .Iterations = CurrentIterations,
            .Hash = Derive(password, salt, CurrentIterations)}
    End Function

    Public Function Matches(password As String) As Boolean
        Dim candidate = Derive(password, Salt, Iterations)
        Return SameBytes(candidate, Hash)
    End Function

    Private Shared Function Derive(password As String, salt As Byte(), iterations As Integer) As Byte()
        Return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, 32)
    End Function

    ''' <summary>Compares every byte regardless of where a difference is, so timing reveals nothing.</summary>
    Private Shared Function SameBytes(a As Byte(), b As Byte()) As Boolean
        If a Is Nothing OrElse b Is Nothing OrElse a.Length <> b.Length Then Return False
        Dim difference = 0
        For i = 0 To a.Length - 1
            difference = difference Or (a(i) Xor b(i))
        Next
        Return difference = 0
    End Function
End Class

Public Class Account
    Public Property Name As String
    Public Property Password As PasswordHash
    Public Property Role As String = "User"
    Public Property Created As Date
End Class

Public Class ServerSettings
    Public Property Port As Integer = Rules.DefaultServerPort
End Class

''' <summary>
''' The server's accounts, bans, word filter and settings, kept as files in one folder.
''' Safe to call from any thread.
''' </summary>
Public Class DataStore
    Private Shared ReadOnly JsonOptions As New JsonSerializerOptions With {.WriteIndented = True}

    Private ReadOnly _lock As New Object()
    Private ReadOnly _accounts As New Dictionary(Of String, Account)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _bans As New List(Of BanInfo)
    Private _filter As New List(Of String)

    Public ReadOnly Property Folder As String
    Public ReadOnly Property Settings As ServerSettings

    Public Sub New(folder As String)
        Me.Folder = folder
        Directory.CreateDirectory(folder)
        For Each item In LoadJson(Of List(Of Account))("accounts.json", New List(Of Account))
            _accounts(item.Name) = item
        Next
        _bans.AddRange(LoadJson(Of List(Of BanInfo))("bans.json", New List(Of BanInfo)))
        Settings = LoadJson(Of ServerSettings)("settings.json", New ServerSettings)
        ReloadFilter()
    End Sub

    Public Function PathOf(fileName As String) As String
        Return Path.Combine(Folder, fileName)
    End Function

    Public Sub SaveSettings()
        SyncLock _lock
            SaveJson("settings.json", Settings)
        End SyncLock
    End Sub

    ' --- Accounts ---

    Public Function FindAccount(name As String) As Account
        If String.IsNullOrEmpty(name) Then Return Nothing
        SyncLock _lock
            Dim found As Account = Nothing
            _accounts.TryGetValue(name, found)
            Return found
        End SyncLock
    End Function

    Public Function AccountList() As List(Of Account)
        SyncLock _lock
            Return _accounts.Values.OrderBy(Function(a) a.Name, StringComparer.OrdinalIgnoreCase).ToList()
        End SyncLock
    End Function

    ''' <summary>False when the name is already taken.</summary>
    Public Function AddAccount(name As String, password As PasswordHash, Optional role As Role = Role.User) As Boolean
        SyncLock _lock
            If _accounts.ContainsKey(name) Then Return False
            _accounts.Add(name, New Account With {
                .Name = name, .Password = password, .Role = role.ToString(), .Created = Date.UtcNow})
            SaveAccounts()
            Return True
        End SyncLock
    End Function

    Public Function SetRole(name As String, role As Role) As Boolean
        SyncLock _lock
            Dim found As Account = Nothing
            If Not _accounts.TryGetValue(name, found) Then Return False
            found.Role = role.ToString()
            SaveAccounts()
            Return True
        End SyncLock
    End Function

    Public Function SetPassword(name As String, password As PasswordHash) As Boolean
        SyncLock _lock
            Dim found As Account = Nothing
            If Not _accounts.TryGetValue(name, found) Then Return False
            found.Password = password
            SaveAccounts()
            Return True
        End SyncLock
    End Function

    Private Sub SaveAccounts()
        SaveJson("accounts.json", _accounts.Values.ToList())
    End Sub

    ' --- Bans ---

    Public Function BanList() As List(Of BanInfo)
        SyncLock _lock
            Return _bans.ToList()
        End SyncLock
    End Function

    ''' <summary>A ban covers both the account and the computer it was used from.</summary>
    Public Function FindBan(name As String, installId As String) As BanInfo
        SyncLock _lock
            Return _bans.FirstOrDefault(
                Function(b) (Not String.IsNullOrEmpty(name) AndAlso String.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)) OrElse
                            (Not String.IsNullOrEmpty(installId) AndAlso b.InstallId = installId))
        End SyncLock
    End Function

    Public Sub AddBan(ban As BanInfo)
        SyncLock _lock
            _bans.RemoveAll(Function(b) String.Equals(b.Name, ban.Name, StringComparison.OrdinalIgnoreCase))
            _bans.Add(ban)
            SaveJson("bans.json", _bans)
        End SyncLock
    End Sub

    Public Function RemoveBan(name As String) As Boolean
        SyncLock _lock
            If _bans.RemoveAll(Function(b) String.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)) = 0 Then Return False
            SaveJson("bans.json", _bans)
            Return True
        End SyncLock
    End Function

    ' --- Language filter: filter.txt, one word per line ---

    Public Function FilterWords() As List(Of String)
        SyncLock _lock
            Return _filter.ToList()
        End SyncLock
    End Function

    Public Sub ReloadFilter()
        SyncLock _lock
            Dim file = PathOf("filter.txt")
            If Not IO.File.Exists(file) Then IO.File.WriteAllText(file, "")
            _filter = IO.File.ReadAllLines(file).
                Select(Function(line) line.Trim()).
                Where(Function(line) line.Length > 0).
                Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        End SyncLock
    End Sub

    ' --- Import from the VB6 server ---

    ''' <summary>
    ''' Copies accounts, roles, bans and filter words out of an old server folder. The old files are
    ''' only read. Accounts that already exist here are left alone.
    ''' </summary>
    Public Function ImportLegacy(oldFolder As String) As String
        Dim ansi = Encoding.Latin1
        Dim separator = ChrW(30)
        Dim accounts = 0, roles = 0, bans = 0, words = 0

        Dim prepared As New List(Of KeyValuePair(Of String, PasswordHash))
        For Each line In ReadOld(oldFolder, "pwdfile.dat", ansi)
            Dim parts = line.Split(separator)
            If parts.Length < 2 Then Continue For
            Dim name = Rules.CleanText(parts(0), MaxLegacyName)
            If name.Length = 0 OrElse parts(1).Length = 0 OrElse FindAccount(name) IsNot Nothing Then Continue For
            prepared.Add(New KeyValuePair(Of String, PasswordHash)(name, PasswordHash.Create(parts(1))))
        Next

        Dim importedNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each item In prepared
            If AddAccount(item.Key, item.Value) Then
                accounts += 1
                importedNames.Add(item.Key)
            End If
        Next

        For Each line In ReadOld(oldFolder, "admin.dat", ansi)
            Dim parts = line.Split(separator)
            If parts.Length < 2 Then Continue For
            Dim role = Rules.ParseRole(parts(1).Trim())
            If role <> Role.User AndAlso importedNames.Contains(parts(0).Trim()) AndAlso SetRole(parts(0).Trim(), role) Then roles += 1
        Next

        For Each line In ReadOld(oldFolder, "banned.dat", ansi)
            ' <MAC address> RS <name> Reason: <reason> - <moderator>
            Dim start = line.IndexOf(separator)
            If start < 0 Then Continue For
            Dim rest = line.Substring(start + 1)
            Dim marker = rest.IndexOf(" Reason: ", StringComparison.Ordinal)
            Dim name = Rules.CleanText(If(marker >= 0, rest.Substring(0, marker), rest), MaxLegacyName)
            If name.Length = 0 OrElse FindBan(name, Nothing) IsNot Nothing Then Continue For
            AddBan(New BanInfo With {
                .Name = name,
                .Reason = If(marker >= 0, Rules.CleanText(rest.Substring(marker + 9), 200), ""),
                .BannedBy = "Imported",
                .BannedAt = Date.UtcNow})
            bans += 1
        Next

        Dim known As New HashSet(Of String)(FilterWords(), StringComparer.OrdinalIgnoreCase)
        Dim additions = ReadOld(oldFolder, "filter.dat", ansi).
            Select(Function(w) w.Trim()).Where(Function(w) w.Length > 0 AndAlso known.Add(w)).ToList()
        If additions.Count > 0 Then
            File.AppendAllText(PathOf("filter.txt"), Environment.NewLine & String.Join(Environment.NewLine, additions) & Environment.NewLine)
            ReloadFilter()
            words = additions.Count
        End If

        Return $"Imported {accounts} accounts, {roles} staff roles, {bans} bans and {words} filter words."
    End Function

    Private Const MaxLegacyName = 40

    Private Shared Function ReadOld(folder As String, name As String, encoding As Encoding) As String()
        Dim full = Path.Combine(folder, name)
        Return If(File.Exists(full), File.ReadAllLines(full, encoding), Array.Empty(Of String)())
    End Function

    ' --- Files ---

    Private Function LoadJson(Of T)(name As String, fallback As T) As T
        If Not File.Exists(PathOf(name)) Then Return fallback
        ' A damaged file stops the server with an error instead of being silently replaced by an empty one.
        Dim value = JsonSerializer.Deserialize(Of T)(File.ReadAllText(PathOf(name)), JsonOptions)
        Return If(value Is Nothing, fallback, value)
    End Function

    Private Sub SaveJson(Of T)(name As String, value As T)
        Dim temporary = PathOf(name & ".tmp")
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, JsonOptions))
        File.Move(temporary, PathOf(name), True)
    End Sub
End Class
