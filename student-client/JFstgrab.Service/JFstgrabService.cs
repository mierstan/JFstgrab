using System.Diagnostics;
using System.Text.Json;
using JFstgrab.Common;

namespace JFstgrab.Service;

/// <summary>
/// JFstgrab 学生端核心服务
/// 启动时按以下顺序加载配置: config.json → 注册表 → 默认值
/// </summary>
public class JFstgrabService : IDisposable
{
    // 教师端服务器地址
    public static string ServerAddress { get; set; } = "127.0.0.1";
    public static int ServerPort { get; set; } = 9452;

    // 启动时加载 config.json
    static JFstgrabService()
    {
        LoadConfigFile();
    }

    /// <summary>从 config.json 加载教师端地址</summary>
    private static void LoadConfigFile()
    {
        try
        {
            var exeDir = Path.GetDirectoryName(Environment.ProcessPath!) ?? ".";
            var configPath = Path.Combine(exeDir, "config.json");
            if (!File.Exists(configPath)) return;

            var json = File.ReadAllText(configPath);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("teacher_address", out var addr))
                ServerAddress = addr.GetString() ?? ServerAddress;
            if (root.TryGetProperty("teacher_port", out var port) && port.TryGetInt32(out var p))
                ServerPort = p;

            Console.WriteLine($"[Config] 从 config.json 加载: ws://{ServerAddress}:{ServerPort}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Config] config.json 读取失败: {ex.Message}");
        }
    }

    private WebSocketClient _wsClient;
    private VolumeController _volumeCtrl;
    private ProcessGuard _processGuard;
    private NetworkController _networkCtrl;
    private WebsiteFilter _websiteFilter;
    private RiskMonitor _riskMonitor;
    private LogDatabase _logDb;

    private CancellationTokenSource _cts = new();
    private bool _disposed;

    // 当前管控状态
    private string _appControlMode = "blacklist"; // "blacklist" | "whitelist"
    private string[] _appBlacklist = [];
    private string[] _appWhitelist = [];
    private string[] _networkWhitelistIps = [];
    private string[] _networkWhitelistDomains = [];
    private WebsiteFilterParams? _websiteFilterParams;
    private float _maxVolume = 1.0f;

    public JFstgrabService()
    {
        _wsClient = new WebSocketClient();
        _volumeCtrl = new VolumeController();
        _processGuard = new ProcessGuard();
        _networkCtrl = new NetworkController();
        _websiteFilter = new WebsiteFilter();
        _riskMonitor = new RiskMonitor();
        _logDb = new LogDatabase();
    }

    /// <summary>启动所有模块</summary>
    public async Task StartAsync(CancellationToken cancel)
    {
        _logDb.Initialize();
        await _logDb.LogAsync("service", "info", "JFstgrab 学生端服务启动");

        // 1. 启动通信模块
        _wsClient.OnMessageReceived += OnMessageReceived;
        _wsClient.OnDisconnected += OnDisconnected;

        // 2. 加载持久化策略
        LoadSavedPolicies();

        // 3. 应用已保存的策略
        _volumeCtrl.ApplyMaxVolume(_maxVolume);
        _volumeCtrl.StartGuard();  // 启动音量守护，学生无法手动改回
        _processGuard.SetMode(_appControlMode);
        if (_appBlacklist.Length > 0) _processGuard.UpdateBlacklist(_appBlacklist);
        if (_appWhitelist.Length > 0) _processGuard.UpdateWhitelist(_appWhitelist);
        if (_websiteFilterParams != null) _websiteFilter.Apply(_websiteFilterParams);

        // 4. 启动进程监控
        _processGuard.StartWatching();

        // 5. 启动风险监测
        _riskMonitor.OnRiskDetected += OnRiskDetected;
        _riskMonitor.Start();

        // 6. 发起连接（异步，带自动重连）
        _ = _wsClient.ConnectAsync(ServerAddress, ServerPort, _cts.Token);

        await _logDb.LogAsync("service", "info", "所有模块启动完成");
    }

    /// <summary>停止所有模块</summary>
    public async Task StopAsync(CancellationToken cancel)
    {
        SavePolicies();

        _cts.Cancel();
        _riskMonitor.Stop();
        _processGuard.StopWatching();
        await _wsClient.DisconnectAsync();

        await _logDb.LogAsync("service", "info", "JFstgrab 学生端服务停止");
    }

    /// <summary>收到教师端消息后的指令分发</summary>
    private async void OnMessageReceived(JfMessage msg)
    {
        // 如果 target 不为空且有值，且不包含本机名或 "all"/"broadcast"，则忽略
        if (msg.Target is { Count: > 0 })
        {
            var myName = Environment.MachineName;
            if (!msg.Target.Contains("all") && !msg.Target.Contains("broadcast") &&
                !msg.Target.Contains(myName, StringComparer.OrdinalIgnoreCase))
                return;
        }

        try
        {
            switch (msg.Type)
            {
                case TeacherCommands.RegisterAck:
                    await HandleRegisterAck(msg);
                    break;
                case TeacherCommands.RequestStatus:
                    await SendStatusReport();
                    break;
                case TeacherCommands.SetVolume:
                    HandleSetVolume(msg);
                    break;
                case TeacherCommands.Mute:
                    HandleMute(msg);
                    break;
                case TeacherCommands.SetAppControlMode:
                    HandleSetAppControlMode(msg);
                    break;
                case TeacherCommands.UpdateAppBlacklist:
                    HandleUpdateAppBlacklist(msg);
                    break;
                case TeacherCommands.UpdateAppWhitelist:
                    HandleUpdateAppWhitelist(msg);
                    break;
                case TeacherCommands.BlockNetwork:
                    HandleBlockNetwork();
                    break;
                case TeacherCommands.RestoreNetwork:
                    HandleRestoreNetwork();
                    break;
                case TeacherCommands.UpdateNetworkWhitelist:
                    HandleUpdateNetworkWhitelist(msg);
                    break;
                case TeacherCommands.UpdateWebsiteFilter:
                    HandleUpdateWebsiteFilter(msg);
                    break;
                case TeacherCommands.LockScreen:
                    HandleLockScreen();
                    break;
                case TeacherCommands.Restart:
                    HandleRestart();
                    break;
                case TeacherCommands.Shutdown:
                    HandleShutdown();
                    break;
                case TeacherCommands.Uninstall:
                    HandleUninstall();
                    break;
                case TeacherCommands.CustomCommand:
                    HandleCustomCommand(msg);
                    break;
                case TeacherCommands.Screenshot:
                    // 截屏功能预留，安全敏感较低时不强制实现
                    await SendAck(msg.Id, "screenshot", "screenshot feature disabled for privacy");
                    break;
                default:
                    await SendAck(msg.Id, "error", $"未知指令类型: {msg.Type}");
                    break;
            }
        }
        catch (Exception ex)
        {
            await _logDb.LogAsync("error", "command", $"指令执行异常 [{msg.Type}]: {ex.Message}");
            await SendAck(msg.Id, "error", ex.Message);
        }
    }

    /// <summary>断线回调：清理状态，等待自动重连</summary>
    private void OnDisconnected(string reason)
    {
        _ = _logDb.LogAsync("connection", "warn", $"与教师端断开: {reason}");
    }

    /// <summary>检测到风险行为 → 立即上报教师端 + 本地日志</summary>
    private async void OnRiskDetected(RiskAlert alert)
    {
        await _logDb.LogAsync("risk", alert.Severity,
            $"[{alert.BehaviorType}] {alert.Behavior}: {alert.Detail}");

        var msg = JfMessage.Create(StudentCommands.RiskAlert, alert, Environment.MachineName);
        await _wsClient.SendAsync(msg);
    }

    #region 指令处理

    private async Task HandleRegisterAck(JfMessage msg)
    {
        var ack = msg.GetParams<RegisterAck>();
        await _logDb.LogAsync("connection", "info",
            $"注册确认: accepted={ack?.Accepted}, group={ack?.AssignedGroup}");
        await SendStatusReport(); // 注册成功后立即上报状态
    }

    private async Task SendStatusReport()
    {
        var status = BuildStatusSnapshot();
        var msg = JfMessage.Create(StudentCommands.StatusReport, status, Environment.MachineName);
        await _wsClient.SendAsync(msg);
    }

    private void HandleSetVolume(JfMessage msg)
    {
        var p = msg.GetParams<VolumeParams>();
        if (p == null) return;
        _maxVolume = Math.Clamp(p.MaxLevel, 0f, 1f);
        _volumeCtrl.ApplyMaxVolume(_maxVolume);
        _volumeCtrl.SetVolume(Math.Clamp(p.Level, 0f, _maxVolume));
        _ = SendAck(msg.Id, "ok", $"音量已设置: {p.Level * 100:F0}%");
    }

    private void HandleMute(JfMessage msg)
    {
        var p = msg.GetParams<MuteParams>();
        if (p == null) return;
        _volumeCtrl.SetMute(p.Mute);
        _ = SendAck(msg.Id, "ok", $"{(p.Mute ? "已静音" : "已取消静音")}");
    }

    private void HandleSetAppControlMode(JfMessage msg)
    {
        var p = msg.GetParams<AppControlModeParams>();
        if (p == null) return;
        _appControlMode = p.Mode;
        _processGuard.SetMode(_appControlMode);
        SavePolicies();
        _ = SendAck(msg.Id, "ok", $"模式已切换: {_appControlMode}");
    }

    private void HandleUpdateAppBlacklist(JfMessage msg)
    {
        var p = msg.GetParams<AppListParams>();
        if (p == null) return;
        _appBlacklist = p.Entries;
        _processGuard.UpdateBlacklist(_appBlacklist);
        SavePolicies();
        SendAck(msg.Id, "ok", $"黑名单已更新: {_appBlacklist.Length} 项");
    }

    private void HandleUpdateAppWhitelist(JfMessage msg)
    {
        var p = msg.GetParams<AppListParams>();
        if (p == null) return;
        _appWhitelist = p.Entries;
        _processGuard.UpdateWhitelist(_appWhitelist);
        SavePolicies();
        SendAck(msg.Id, "ok", $"白名单已更新: {_appWhitelist.Length} 项");
    }

    private void HandleBlockNetwork()
    {
        _networkCtrl.BlockAll();
        SendAck("", "ok", "已断网");
    }

    private void HandleRestoreNetwork()
    {
        _networkCtrl.RestoreAll();
        SendAck("", "ok", "网络已恢复");
    }

    private void HandleUpdateNetworkWhitelist(JfMessage msg)
    {
        var p = msg.GetParams<NetworkWhitelistParams>();
        if (p == null) return;
        _networkWhitelistIps = p.IpRanges;
        _networkWhitelistDomains = p.Domains;
        _networkCtrl.UpdateWhitelist(p.IpRanges, p.Domains);
        SendAck(msg.Id, "ok", "网络白名单已更新");
    }

    private void HandleUpdateWebsiteFilter(JfMessage msg)
    {
        var p = msg.GetParams<WebsiteFilterParams>();
        if (p == null) return;
        _websiteFilterParams = p;
        _websiteFilter.Apply(p);
        SavePolicies();
        SendAck(msg.Id, "ok", $"网站过滤已更新, 模式: {p.Mode}");
    }

    private void HandleLockScreen()
    {
        NativeMethods.LockWorkStation();
        SendAck("", "ok", "已锁屏");
    }

    private void HandleRestart()
    {
        SendAck("", "ok", "系统即将重启");
        Task.Delay(3000).ContinueWith(_ =>
        {
            var psi = new ProcessStartInfo("shutdown", "/r /t 0 /f")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            Process.Start(psi);
        });
    }

    private void HandleShutdown()
    {
        SendAck("", "ok", "系统即将关机");
        Task.Delay(3000).ContinueWith(_ =>
        {
            var psi = new ProcessStartInfo("shutdown", "/s /t 0 /f")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            Process.Start(psi);
        });
    }

    private void HandleUninstall()
    {
        // 卸载流程：停止监控 → 恢复所有限制 → 删除服务 → 退出
        SendAck("", "ok", "正在卸载...");
        Task.Run(async () =>
        {
            await Task.Delay(2000);
            _processGuard.StopWatching();
            _networkCtrl.RestoreAll();
            _websiteFilter.Remove();
            try { ServiceInstaller.Uninstall("JFstgrabSvc"); } catch { /* 服务可能已删除 */ }
            Environment.Exit(0);
        });
    }

    private async void HandleCustomCommand(JfMessage msg)
    {
        var p = msg.GetParams<CustomCommandParams>();
        if (p == null) return;

        try
        {
            var psi = new ProcessStartInfo(p.Command, p.Args ?? "")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var proc = Process.Start(psi);
            if (proc == null)
            {
                await SendAck(msg.Id, "error", "无法启动进程");
                return;
            }

            var timeout = p.TimeoutSec > 0 ? p.TimeoutSec * 1000 : 30000;
            proc.WaitForExit(timeout);
            if (!proc.HasExited) { proc.Kill(); }

            var output = await proc.StandardOutput.ReadToEndAsync();
            var error = await proc.StandardError.ReadToEndAsync();
            await SendAck(msg.Id, "ok", $"exit={proc.ExitCode}\n{output}\n{error}");
        }
        catch (Exception ex)
        {
            await SendAck(msg.Id, "error", ex.Message);
        }
    }

    #endregion

    /// <summary>构建当前状态快照</summary>
    private StudentStatus BuildStatusSnapshot()
    {
        return new StudentStatus
        {
            MachineName = Environment.MachineName,
            IpAddress = _wsClient.LocalIp ?? "",
            Volume = _volumeCtrl.GetCurrentVolume(),
            Muted = _volumeCtrl.IsMuted(),
            AppControlMode = _appControlMode,
            RunningProcesses = _processGuard.GetRunningProcessSnapshot(),
            NetworkBlocked = _networkCtrl.IsBlocked,
            WebsiteFilterEnabled = _websiteFilterParams != null,
            Online = true,
            LastHeartbeat = DateTime.UtcNow.ToString("o")
        };
    }

    /// <summary>向教师端发送确认消息</summary>
    private async Task SendAck(string replyToId, string status, string message)
    {
        var ack = new JfMessage
        {
            Type = StudentCommands.Ack,
            Id = replyToId,
            Timestamp = DateTime.UtcNow.ToString("o"),
            Source = Environment.MachineName,
            Params = JsonSerializer.SerializeToElement(new { status, message })
        };
        await _wsClient.SendAsync(ack);
    }

    /// <summary>持久化当前策略到注册表，启动时恢复</summary>
    private void SavePolicies()
    {
        try
        {
            var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(
                @"SOFTWARE\JFstgrab\Policies");
            if (key == null) return;
            key.SetValue("AppControlMode", _appControlMode);
            key.SetValue("MaxVolume", _maxVolume);
            key.SetValue("AppBlacklist", string.Join("|", _appBlacklist));
            key.SetValue("AppWhitelist", string.Join("|", _appWhitelist));
            key.Close();
        }
        catch { /* 静默失败，不影响主要功能 */ }
    }

    private void LoadSavedPolicies()
    {
        try
        {
            var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\JFstgrab\Policies");
            if (key == null) return;

            _appControlMode = key.GetValue("AppControlMode") as string ?? "blacklist";
            _maxVolume = Convert.ToSingle(key.GetValue("MaxVolume") ?? 1.0f);

            var blStr = key.GetValue("AppBlacklist") as string;
            if (!string.IsNullOrEmpty(blStr))
                _appBlacklist = blStr.Split('|', StringSplitOptions.RemoveEmptyEntries);

            var wlStr = key.GetValue("AppWhitelist") as string;
            if (!string.IsNullOrEmpty(wlStr))
                _appWhitelist = wlStr.Split('|', StringSplitOptions.RemoveEmptyEntries);

            key.Close();
        }
        catch { /* 加载失败使用默认值 */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Dispose();
        _wsClient.Dispose();
        _volumeCtrl.Dispose();
        _processGuard.Dispose();
        _riskMonitor.Dispose();
        _logDb.Dispose();
    }
}
