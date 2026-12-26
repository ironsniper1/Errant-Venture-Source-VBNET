Imports System.Text.Json
Imports System.Text.Json.Serialization

''' <summary>Every message type used on the wire. These replace the old four-character codes.</summary>
Public NotInheritable Class MsgType
    Private Sub New()
    End Sub

    ' Lobby: client to server
    Public Const Hello = "hello"
    Public Const Login = "login"
    Public Const Register = "register"
    Public Const SetStatus = "setStatus"
    Public Const RoomOpen = "roomOpen"
    Public Const RoomUpdate = "roomUpdate"
    Public Const RoomClose = "roomClose"
    Public Const RoomJoin = "roomJoin"
    Public Const Kick = "kick"
    Public Const Ban = "ban"
    Public Const Unban = "unban"
    Public Const BanList = "banList"
    Public Const SetRole = "setRole"
    Public Const Pong = "pong"

    ' Lobby: server to client
    Public Const Welcome = "welcome"
    Public Const LoggedIn = "loggedIn"
    Public Const LoginFailed = "loginFailed"
    Public Const Registered = "registered"
    Public Const RegisterFailed = "registerFailed"
    Public Const RoleChanged = "roleChanged"
    Public Const Players = "players"
    Public Const Rooms = "rooms"
    Public Const Joined = "joined"
    Public Const Left = "left"
    Public Const Kicked = "kicked"
    Public Const Notice = "notice"
    Public Const RoomOpened = "roomOpened"
    Public Const RoomRefused = "roomRefused"
    Public Const RoomTicket = "roomTicket"
    Public Const RoomAddress = "roomAddress"
    Public Const Ping = "ping"

    ' Lobby: both directions
    Public Const Chat = "chat"
    Public Const Page = "page"

    ' Game room: guest and host, connected directly
    Public Const RoomHello = "roomHello"
    Public Const RoomMembers = "roomMembers"
    Public Const RoomLaunch = "roomLaunch"
    Public Const RoomClosed = "roomClosed"
    Public Const RoomPasswordNeeded = "roomPasswordNeeded"
End Class

''' <summary>One message. Only the fields a message type needs are filled in; the rest are not sent.</summary>
Public Class Message
    Public Property Type As String
    Public Property Name As String
    Public Property Password As String
    Public Property Text As String
    Public Property Target As String
    Public Property Status As String
    Public Property Role As String
    Public Property Version As String
    Public Property InstallId As String
    Public Property Address As String
    Public Property Port As Integer
    Public Property Fingerprint As String
    Public Property RoomId As Integer
    Public Property Title As String
    Public Property Game As String
    Public Property MaxPlayers As Integer
    Public Property HasPassword As Boolean
    Public Property Ticket As String
    Public Property Names As List(Of String)
    Public Property Players As List(Of PlayerInfo)
    Public Property Rooms As List(Of RoomInfo)
    Public Property Bans As List(Of BanInfo)

    Private Shared ReadOnly Options As New JsonSerializerOptions With {
        .DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        .PropertyNamingPolicy = JsonNamingPolicy.CamelCase}

    Public Sub New()
    End Sub

    Public Sub New(type As String)
        Me.Type = type
    End Sub

    Public Function ToBytes() As Byte()
        Return JsonSerializer.SerializeToUtf8Bytes(Me, Options)
    End Function

    Public Shared Function FromBytes(data As Byte()) As Message
        Dim text = System.Text.Encoding.UTF8.GetString(data)
        Dim result = JsonSerializer.Deserialize(Of Message)(text, Options)
        If result Is Nothing OrElse String.IsNullOrEmpty(result.Type) Then
            Throw New JsonException("Message has no type.")
        End If
        Return result
    End Function
End Class

Public Class PlayerInfo
    Public Property Name As String
    ''' <summary>L lurking, A away, H hosting, G guest in a room, P playing.</summary>
    Public Property Status As String
    Public Property Role As String
    ''' <summary>Round trip to the server in milliseconds; -1 until it has been measured.</summary>
    Public Property Latency As Integer
End Class

Public Class RoomInfo
    Public Property Id As Integer
    Public Property Title As String
    Public Property Game As String
    Public Property MaxPlayers As Integer
    Public Property Host As String
    Public Property HasPassword As Boolean
    Public Property Members As New List(Of String)
End Class

Public Class BanInfo
    Public Property Name As String
    Public Property InstallId As String
    Public Property Reason As String
    Public Property BannedBy As String
    Public Property BannedAt As Date
End Class

Public NotInheritable Class PlayerStatus
    Private Sub New()
    End Sub
    Public Const Lurking = "L"
    Public Const Away = "A"
    Public Const Hosting = "H"
    Public Const Guest = "G"
    Public Const Playing = "P"

    Public Shared Function IsValid(value As String) As Boolean
        Return value IsNot Nothing AndAlso value.Length = 1 AndAlso "LAHGP".Contains(value)
    End Function
End Class

Public NotInheritable Class GameCode
    Private Sub New()
    End Sub
    Public Const Xvt = "XVT"
    Public Const Bop = "BOP"
    Public Const Xwa = "XWA"

    Public Shared ReadOnly All As String() = {Xvt, Bop, Xwa}

    Public Shared Function IsValid(value As String) As Boolean
        Return Array.IndexOf(All, value) >= 0
    End Function

    Public Shared Function DisplayName(code As String) As String
        Select Case code
            Case Xvt : Return "X-Wing vs. TIE Fighter"
            Case Bop : Return "Balance of Power"
            Case Xwa : Return "X-Wing Alliance"
            Case Else : Return code
        End Select
    End Function
End Class

''' <summary>Ordered from least to most powerful, so ranks can be compared.</summary>
Public Enum Role
    User = 0
    Moderator = 1
    Admin = 2
    SuperAdmin = 3
End Enum
