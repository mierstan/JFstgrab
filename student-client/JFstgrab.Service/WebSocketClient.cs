using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using JFstgrab.Common;

namespace JFstgrab.Service;

/// <summary>
/// WebSocket 客户端 — 负责与教师端的长连接通信
/// 特性：自动重连（指数退避）、心跳维持、消息收发
/// </summary>
public class WebSocketClient : IDisposable
{
    private ClientWebSocket? _socket;
    private CancellationTokenSource? _internalCts;
    private CancellationToken _externalCancel;
    private string _serverHost = "";
    private int _serverPort = 9452;

    // 重连策略：初始1秒，翻倍递增，最大60秒
    private int _reconnectDelaySec = 1;
    private const int MaxReconnectDelaySec = 60;

    // 心跳间隔：教师端15秒无心跳标记离线，学生端每5秒发送
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(5);

    /// <summary>收到消息事件</summary>
    public event Action<JfMessage>? OnMessageReceived;

    /// <summary>连接断开事件（reason 为断开原因）</summary>
    public event Action<string>? OnDisconnected;

    /// <summary>本机 IP 地址（连接到教师端后获取）</summary>
    public string? LocalIp { get; private set; }

    private bool _disposed;

    /// <summary>发起连接（含自动重连循环）</summary>
    public async Task ConnectAsync(string host, int port, CancellationToken cancel)
    {
        _serverHost = host;
        _serverPort = port;
        _externalCancel = cancel;
        _internalCts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        LocalIp = ResolveLocalIp();

        while (!cancel.IsCancellationRequested)
        {
            try
            {
                _socket?.Dispose();
                _socket = new ClientWebSocket();
                _socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);

                var uri = new Uri($"ws://{host}:{port}/student");
                using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, timeoutCts.Token);
                await _socket.ConnectAsync(uri, linked.Token);

                // 连接成功，重置重连延迟
                _reconnectDelaySec = 1;
                Console.WriteLine($"[WS] 已连接到教师端 {host}:{port}");

                // 发送注册消息
                await SendRegistration();

                // 启动收发循环
                var recvTask = ReceiveLoop(_internalCts.Token);
                var heartbeatTask = HeartbeatLoop(_internalCts.Token);

                await Task.WhenAny(recvTask, heartbeatTask);

                // 如果走到这里，说明其中一条循环异常退出
                _internalCts.Cancel();
                OnDisconnected?.Invoke("通信循环中断");
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Console.WriteLine($"[WS] 连接失败: {ex.Message}，{_reconnectDelaySec}秒后重试...");
                OnDisconnected?.Invoke(ex.Message);
            }

            // 指数退避等待
            if (!cancel.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(_reconnectDelaySec), cancel); } catch { break; }
                _reconnectDelaySec = Math.Min(_reconnectDelaySec * 2, MaxReconnectDelaySec);
            }
        }
    }

    /// <summary>发送注册消息</summary>
    private async Task SendRegistration()
    {
        var reg = new RegisterRequest
        {
            MachineName = Environment.MachineName,
            IpAddress = LocalIp ?? "",
            OsVersion = Environment.OSVersion.VersionString
        };
        var msg = JfMessage.Create(StudentCommands.Register, reg, Environment.MachineName);
        await SendAsync(msg);
    }

    /// <summary>接收循环：持续读取 WebSocket 消息</summary>
    private async Task ReceiveLoop(CancellationToken cancel)
    {
        var buffer = new byte[65536];
        var messageBuffer = new List<byte>();

        while (_socket?.State == WebSocketState.Open && !cancel.IsCancellationRequested)
        {
            var result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancel);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                OnDisconnected?.Invoke("服务端关闭连接");
                return;
            }

            messageBuffer.AddRange(new ArraySegment<byte>(buffer, 0, result.Count));

            // 收到完整帧后解析
            if (result.EndOfMessage)
            {
                var msg = ParseMessage(messageBuffer.ToArray());
                messageBuffer.Clear();
                if (msg != null)
                    OnMessageReceived?.Invoke(msg);
            }
        }
    }

    /// <summary>心跳循环：定时发送心跳包</summary>
    private async Task HeartbeatLoop(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            await Task.Delay(HeartbeatInterval, cancel);

            if (_socket?.State != WebSocketState.Open) return;

            var hb = new JfMessage
            {
                Type = StudentCommands.Heartbeat,
                Source = Environment.MachineName
            };
            await SendRawAsync(hb.Serialize(), cancel);
        }
    }

    /// <summary>发送 JfMessage</summary>
    public async Task SendAsync(JfMessage msg)
    {
        if (_socket?.State != WebSocketState.Open) return;
        await SendRawAsync(msg.Serialize(), _internalCts?.Token ?? CancellationToken.None);
    }

    /// <summary>发送原始字节</summary>
    private async Task SendRawAsync(byte[] data, CancellationToken cancel)
    {
        if (_socket?.State != WebSocketState.Open) return;
        try
        {
            await _socket.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Text, true, cancel);
        }
        catch (WebSocketException ex)
        {
            Console.WriteLine($"[WS] 发送失败: {ex.Message}");
            OnDisconnected?.Invoke(ex.Message);
        }
    }

    /// <summary>断开连接</summary>
    public async Task DisconnectAsync()
    {
        _internalCts?.Cancel();
        if (_socket?.State == WebSocketState.Open)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "客户端主动关闭", cts.Token);
            }
            catch { /* 忽略关闭时的异常 */ }
        }
    }

    /// <summary>解析 JSON 消息</summary>
    private static JfMessage? ParseMessage(byte[] data)
    {
        try
        {
            return JsonSerializer.Deserialize<JfMessage>(data, JsonContext.Default.Options);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WS] 消息解析失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>获取本机 IPv4 地址</summary>
    private static string? ResolveLocalIp()
    {
        try
        {
            var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
            return host.AddressList.FirstOrDefault(
                ip => ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                      && !ip.ToString().StartsWith("127.")
            )?.ToString();
        }
        catch { return "0.0.0.0"; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _internalCts?.Cancel();
        _internalCts?.Dispose();
        _socket?.Dispose();
    }
}
