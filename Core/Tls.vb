Imports System.IO
Imports System.Net.Security
Imports System.Net.Sockets
Imports System.Security.Cryptography
Imports System.Security.Cryptography.X509Certificates
Imports System.Threading

''' <summary>
''' Encryption without a certificate authority. Servers and room hosts use self-signed certificates,
''' which clients recognise by fingerprint (the way SSH recognises host keys).
''' </summary>
Public NotInheritable Class Tls
    Private Sub New()
    End Sub

    Private Const HandshakeSeconds = 15

    Public Shared Function CreateCertificate(commonName As String) As X509Certificate2
        Return LoadCertificate(CreatePfx(commonName))
    End Function

    ''' <summary>Loads the certificate from disk, creating it the first time.</summary>
    Public Shared Function LoadOrCreateCertificate(path As String, commonName As String) As X509Certificate2
        If Not File.Exists(path) Then File.WriteAllBytes(path, CreatePfx(commonName))
        Return LoadCertificate(File.ReadAllBytes(path))
    End Function

    Private Shared Function CreatePfx(commonName As String) As Byte()
        Using key = RSA.Create(2048)
            Dim request As New CertificateRequest("CN=" & commonName, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            Using cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(20))
                Return cert.Export(X509ContentType.Pfx)
            End Using
        End Using
    End Function

    Private Shared Function LoadCertificate(pfx As Byte()) As X509Certificate2
        ' Windows' TLS needs a key held in a key store, so the certificate goes through a PFX.
        Return X509CertificateLoader.LoadPkcs12(pfx, Nothing, X509KeyStorageFlags.UserKeySet)
    End Function

    Public Shared Function Fingerprint(cert As X509Certificate) As String
        Return cert.GetCertHashString(HashAlgorithmName.SHA256)
    End Function

    ''' <summary>Groups a fingerprint in fours so that people can compare it.</summary>
    Public Shared Function Readable(fingerprint As String) As String
        If String.IsNullOrEmpty(fingerprint) Then Return ""
        Dim groups As New List(Of String)
        For i = 0 To fingerprint.Length - 1 Step 4
            groups.Add(fingerprint.Substring(i, Math.Min(4, fingerprint.Length - i)))
        Next
        Return String.Join(" ", groups)
    End Function

    Public Shared Async Function AcceptAsync(client As TcpClient, cert As X509Certificate2) As Task(Of SslStream)
        client.NoDelay = True
        Dim stream As New SslStream(client.GetStream(), False)
        Try
            Using timeout As New CancellationTokenSource(TimeSpan.FromSeconds(HandshakeSeconds))
                Dim options As New SslServerAuthenticationOptions With {
                    .ServerCertificate = cert, .ClientCertificateRequired = False}
                Await stream.AuthenticateAsServerAsync(options, timeout.Token).ConfigureAwait(False)
            End Using
            Return stream
        Catch
            stream.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>
    ''' Connects and completes the handshake. The caller MUST check the returned fingerprint
    ''' before sending anything.
    ''' </summary>
    Public Shared Async Function ConnectAsync(host As String, port As Integer) As Task(Of TlsClientResult)
        ' IPv4 only: the games this lobby launches do not support IPv6.
        Dim client As New TcpClient(AddressFamily.InterNetwork)
        Try
            Dim seen As String = Nothing
            Using timeout As New CancellationTokenSource(TimeSpan.FromSeconds(HandshakeSeconds))
                Try
                    Await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(False)
                    client.NoDelay = True
                    Dim stream As New SslStream(client.GetStream(), False)
                    Dim options As New SslClientAuthenticationOptions With {
                        .TargetHost = "ErrantVenture",
                        .RemoteCertificateValidationCallback =
                            Function(sender, cert, chain, errors)
                                If cert Is Nothing Then Return False
                                seen = Fingerprint(cert)
                                Return True
                            End Function}
                    Await stream.AuthenticateAsClientAsync(options, timeout.Token).ConfigureAwait(False)
                    Return New TlsClientResult With {.Client = client, .Stream = stream, .Fingerprint = seen}
                Catch ex As OperationCanceledException
                    Throw New TimeoutException("No answer from " & host & " on port " & port.ToString() & ".")
                End Try
            End Using
        Catch
            client.Dispose()
            Throw
        End Try
    End Function
End Class

Public Class TlsClientResult
    Public Property Client As TcpClient
    Public Property Stream As SslStream
    Public Property Fingerprint As String
End Class
