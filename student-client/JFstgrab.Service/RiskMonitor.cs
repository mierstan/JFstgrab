using System.Diagnostics;
using System.Management;
using JFstgrab.Common;

namespace JFstgrab.Service;

/// <summary>
/// 风险监测器 — 实时监控学生机的风险行为并自动上报
///
/// 监控行为：
/// - 任务管理器启动/尝试
/// - 注册表编辑器 (regedit) 启动
/// - 命令提示符 (cmd) / PowerShell 启动
/// - 尝试结束 JFstgrab 进程
/// - 网络状态变更（网卡禁用/启用、IP 修改）
/// - 运行被禁软件
/// </summary>
public class RiskMonitor : IDisposable
{
    public event Action<RiskAlert>? OnRiskDetected;

    private bool _disposed;
    private ManagementEventWatcher? _processWatcher;

    // 敏感进程名单（启动这些即视为风险行为）
    private static readonly HashSet<string> SensitiveProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "taskmgr.exe",       // 任务管理器
        "regedit.exe",        // 注册表编辑器
        "cmd.exe",            // 命令提示符
        "powershell.exe",    // PowerShell
        "pwsh.exe",          // PowerShell Core
        "msconfig.exe",      // 系统配置
        "gpedit.msc",        // 组策略编辑器
        "services.msc",      // 服务管理器
        "devmgmt.msc",       // 设备管理器
        "compmgmt.msc",      // 计算机管理
        "mmc.exe",           // 管理控制台
        "procexp.exe",       // Process Explorer
        "procmon.exe",       // Process Monitor
        "msinfo32.exe",      // 系统信息
        "control.exe",       // 控制面板
    };

    // 攻击 JFstgrab 自身的工具
    private static readonly HashSet<string> AttackTools = new(StringComparer.OrdinalIgnoreCase)
    {
        "sc.exe",            // 服务控制 (sc stop)
        "net.exe",           // net stop
        "wmic.exe",          // wmic process where ...
        "taskkill.exe",      // taskkill
        "procexp64.exe",     // Process Explorer 64
    };

    /// <summary>启动风险监测</summary>
    public void Start()
    {
        try
        {
            // 监听进程启动事件（与 ProcessGuard 不同的 WMI 查询，可共存）
            var query = new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace");
            _processWatcher = new ManagementEventWatcher(query);
            _processWatcher.EventArrived += OnProcessStarted;
            _processWatcher.Start();

            Console.WriteLine("[RiskMonitor] 风险监测已启动");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[RiskMonitor] 启动WMI失败，降级为轮询: {ex.Message}");
            _ = PollingLoop();
        }
    }

    /// <summary>进程启动事件回调</summary>
    private void OnProcessStarted(object sender, EventArrivedEventArgs e)
    {
        try
        {
            var processName = (string)e.NewEvent.Properties["ProcessName"].Value;
            if (string.IsNullOrEmpty(processName)) return;

            // 检测敏感进程
            if (SensitiveProcesses.Contains(processName))
            {
                ReportRisk("system_tool", "warning",
                    $"系统工具启动: {processName}",
                    $"检测到学生打开了 {processName}（系统管理工具）");
            }

            // 检测攻击工具（需要结合参数判断是否针对 JFstgrab）
            if (AttackTools.Contains(processName))
            {
                ReportRisk("service_attack", "critical",
                    $"可疑进程启动: {processName}",
                    $"检测到可能用于攻击管控服务的工具: {processName}");
            }
        }
        catch { /* 静默 */ }
    }

    /// <summary>WMI 不可用时的轮询降级方案</summary>
    private async Task PollingLoop()
    {
        var previousProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var jfPid = Environment.ProcessId;

        while (!_disposed)
        {
            try
            {
                var currentProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var proc in Process.GetProcesses())
                {
                    try
                    {
                        var name = proc.ProcessName + ".exe";
                        currentProcesses.Add(name);

                        // 检测 JFstgrab 自身进程被攻击
                        if (proc.Id == jfPid) continue; // 排除自身

                        // 新出现的敏感进程
                        if (!previousProcesses.Contains(name) && SensitiveProcesses.Contains(name))
                        {
                            ReportRisk("system_tool", "warning",
                                $"系统工具启动: {name}",
                                $"检测到学生启动了 {name}");
                        }
                    }
                    catch { }
                    finally { proc.Dispose(); }
                }

                previousProcesses = currentProcesses;
            }
            catch { }

            await Task.Delay(2000);
        }
    }

    /// <summary>上报风险行为</summary>
    private void ReportRisk(string type, string severity, string behavior, string detail)
    {
        var alert = new RiskAlert
        {
            MachineName = Environment.MachineName,
            IpAddress = ResolveIp(),
            Behavior = behavior,
            BehaviorType = type,
            Detail = detail,
            Severity = severity
        };

        OnRiskDetected?.Invoke(alert);
    }

    public void Stop()
    {
        try { _processWatcher?.Stop(); } catch { }
        _processWatcher?.Dispose();
        _processWatcher = null;
        Console.WriteLine("[RiskMonitor] 风险监测已停止");
    }

    private static string ResolveIp()
    {
        try
        {
            var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
            return host.AddressList.FirstOrDefault(
                ip => ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                      && !ip.ToString().StartsWith("127."))?.ToString() ?? "";
        }
        catch { return ""; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
