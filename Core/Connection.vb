Imports System.IO
Imports System.Net
Imports System.Net.Security
Imports System.Net.Sockets
Imports System.Threading
Imports System.Threading.Channels

''' <summary>
''' An encrypted connection that carries whole messages: a four-byte length, then JSON.
''' The original split TCP data on a marker character and lost messages that arrived in pieces.
''' </summary>
Public NotInheritable Class Connection
    Private ReadOnly _client As TcpClient
    Private ReadOnly _stream As SslStream
    Private ReadOnly _maxIncoming As Integer
    Private ReadOnly _outgoing As Channel(Of Byte()) = Channel.CreateBounded(Of Byte())(1000)
    Private ReadOnly _stop As New CancellationTokenSource()
    Private _closed As Integer

    Public ReadOnly Property RemoteAddress As IPAddress
    Public ReadOnly Property LocalAddress As IPAddress

    ''' <summary>With pings every few seconds, silence this long means the other side is gone.</summary>
    Public Property IdleTimeout As TimeSpan = TimeSpan.FromSeconds(30)

    Public Sub New(client As TcpClient, stream As SslStream, maxIncoming As Integer)
        _client = client
        _stream = stream
        _maxIncoming = maxIncoming
        RemoteAddress = DirectCast(client.Client.RemoteEndPoint, IPEndPoint).Address
        LocalAddress = DirectCast(client.Client.LocalEndPoint, IPEndPoint).Address
    End Sub

    Public ReadOnly Property IsClosed As Boolean
        Get
            Return Volatile.Read(_closed) <> 0
        End Get
    End Property

    ''' <summary>Queues a message. Never blocks; a peer too slow to keep up is disconnected.</summary>
    Public Sub Send(message As Message)
        SendRaw(message.ToBytes())
    End Sub

    Public Sub SendRaw(payload As Byte())
        If IsClosed Then Return
        If Not _outgoing.Writer.TryWrite(payload) Then
            ' False also means "already finishing", in which case the queue is allowed to drain.
            If Not _outgoing.Reader.Completion.IsCompleted AndAlso _outgoing.Reader.Count >= 1000 Then Close()
        End If
    End Sub

    ''' <summary>Sends what is queued, then closes.</summary>
    Public Sub CloseAfterSending()
        _outgoing.Writer.TryComplete()
        CloseLater()
    End Sub

    Private Async Sub CloseLater()
        ' Backstop for a peer that never reads what was queued.
        Await Task.Delay(3000).ConfigureAwait(False)
        Close()
    End Sub

    Public Sub Close()
        If Interlocked.Exchange(_closed, 1) <> 0 Then Return
        _outgoing.Writer.TryComplete()
        _stop.Cancel()
        _client.Dispose()
    End Sub

    ''' <summary>
    ''' Runs until the connection ends, handing each message to the handler in order.
    ''' Network failures end it normally; they are not thrown.
    ''' </summary>
    Public Async Function RunAsync(handler As Func(Of Message, Task)) As Task
        Dim writer = WriteLoopAsync()
        Try
            Do
                Dim message = Await ReadAsync().ConfigureAwait(False)
                If message Is Nothing Then Exit Do
                Await handler(message).ConfigureAwait(False)
            Loop
        Catch ex As Exception When IsExpected(ex)
        Finally
            Close()
        End Try
        Await writer.ConfigureAwait(False)
        _stream.Dispose()
    End Function

    Private Async Function ReadAsync() As Task(Of Message)
        Using timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token)
            timeout.CancelAfter(IdleTimeout)
            Dim header(3) As Byte
            Await _stream.ReadExactlyAsync(header, 0, 4, timeout.Token).ConfigureAwait(False)
            Dim length = BitConverter.ToInt32(header, 0)
            If length <= 0 OrElse length > _maxIncoming Then Return Nothing
            Dim body(length - 1) As Byte
            Await _stream.ReadExactlyAsync(body, 0, length, timeout.Token).ConfigureAwait(False)
            Return Message.FromBytes(body)
        End Using
    End Function

    Private Async Function WriteLoopAsync() As Task
        Try
            While Await _outgoing.Reader.WaitToReadAsync(_stop.Token).ConfigureAwait(False)
                Dim payload As Byte() = Nothing
                While _outgoing.Reader.TryRead(payload)
                    Dim frame(payload.Length + 3) As Byte
                    BitConverter.GetBytes(payload.Length).CopyTo(frame, 0)
                    payload.CopyTo(frame, 4)
                    Await _stream.WriteAsync(frame, 0, frame.Length, _stop.Token).ConfigureAwait(False)
                End While
            End While
            Await _stream.ShutdownAsync().ConfigureAwait(False)
        Catch ex As Exception When IsExpected(ex)
        End Try
        Close()
    End Function

    Private Shared Function IsExpected(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse TypeOf ex Is SocketException OrElse
            TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is ObjectDisposedException OrElse
            TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Text.Json.JsonException OrElse
            TypeOf ex Is ComponentModel.Win32Exception
    End Function
End Class
