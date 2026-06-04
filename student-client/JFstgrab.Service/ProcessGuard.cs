using System.Diagnostics;
using System.Management;

namespace JFstgrab.Service;

/// <summary>
/// 进程守卫 — 实现程序黑名单/白名单模式拦截
/// 
/// 【用户态方案（当前实现）】
/// - 通过 WMI Win32_ProcessStartTrace 事件实时监听进程创建
/// - 匹配黑名单/白名单规则后，调用 TerminateProcess 立即结束
/// - 优点：纯用户态，无驱动签名需求，部署简单
/// - 缺点：存在微秒级窗口期（进程已启动但尚未终止）
///
/// 【内核态方案（加固备用）】
/// - 注册 PsSetCreateProcessNotifyRoutine 回调，在进程创建前拦截
/// - 提供完整的驱动框架代码在 JFstgrab.Driver/DriverEntry.c
/// - 优点：零窗口期，无法被绕开
/// - 缺点：需要 EV 签名，部署复杂
/// </summary>
public class ProcessGuard : IDisposable
{
    private ManagementEventWatcher? _watcher;
    private string _mode = "blacklist"; // "blacklist" | "whitelist"
    private HashSet<string> _blacklist = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _whitelist = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    // 系统关键进程白名单（即使是黑名单模式也永远放行，防止误杀系统）
    private static readonly HashSet<string> SystemProtected = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "System Idle Process", "Registry", "smss.exe", "csrss.exe",
        "wininit.exe", "services.exe", "lsass.exe", "svchost.exe",
        "winlogon.exe", "dwm.exe", "explorer.exe", "JFstgrab.Service.exe"
    };

    // 允许白名单模式下始终运行的进程（系统必需的）
    private static readonly HashSet<string> WhitelistFallback = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "dwm.exe", "winlogon.exe", "JFstgrab.Service.exe",
        "JFstgrab.Tray.exe", "conhost.exe"
    };

    /// <summary>设置管控模式</summary>
    public void SetMode(string mode)
    {
        _mode = mode.ToLowerInvariant() switch
        {
            "whitelist" => "whitelist",
            _ => "blacklist"
        };
    }

    /// <summary>更新黑名单（按进程名或路径匹配）</summary>
    public void UpdateBlacklist(string[] entries)
    {
        lock (_blacklist) { _blacklist = new HashSet<string>(entries, StringComparer.OrdinalIgnoreCase); }
    }

    /// <summary>更新白名单（按进程名或路径匹配）</summary>
    public void UpdateWhitelist(string[] entries)
    {
        lock (_whitelist) { _whitelist = new HashSet<string>(entries, StringComparer.OrdinalIgnoreCase); }
    }

    /// <summary>启动 WMI 进程创建事件监听</summary>
    public void StartWatching()
    {
        try
        {
            var query = new WqlEventQuery(
                "SELECT * FROM Win32_ProcessStartTrace");

            // 在独立线程中监听，不阻塞服务主循环
            _watcher = new ManagementEventWatcher(query);
            _watcher.EventArrived += OnProcessStarted;
            _watcher.Start();

            Console.WriteLine("[ProcessGuard] WMI 进程监控已启动");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ProcessGuard] 启动WMI监控失败: {ex.Message}");
            // WMI 不可用时降级为轮询模式
            _ = PollingFallbackAsync();
        }
    }

    /// <summary>进程创建事件回调 — 判断是否应阻止</summary>
    private void OnProcessStarted(object sender, EventArrivedEventArgs e)
    {
        try
        {
            var processName = (string)e.NewEvent.Properties["ProcessName"].Value;
            var processId = Convert.ToUInt32(e.NewEvent.Properties["ProcessID"].Value);

            if (string.IsNullOrEmpty(processName)) return;

            // 系统保护进程始终放行
            if (SystemProtected.Contains(processName)) return;

            bool shouldBlock;

            if (_mode == "whitelist")
            {
                // 白名单模式：不在白名单内的进程一律阻止
                shouldBlock = !_whitelist.Contains(processName) && !WhitelistFallback.Contains(processName);
            }
            else
            {
                // 黑名单模式：在黑名单内的进程才阻止
                shouldBlock = _blacklist.Contains(processName);
            }

            if (shouldBlock)
            {
                KillProcessById(processId);
                Console.WriteLine($"[ProcessGuard] 已阻止进程: {processName} (PID: {processId}, 模式: {_mode})");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ProcessGuard] 进程检查异常: {ex.Message}");
        }
    }

    /// <summary>WMI 不可用时的降级轮询方案（每 1 秒扫描一次）</summary>
    private async Task PollingFallbackAsync()
    {
        Console.WriteLine("[ProcessGuard] 降级为轮询模式");
        while (!_disposed)
        {
            try
            {
                var procs = Process.GetProcesses();
                foreach (var proc in procs)
                {
                    try
                    {
                        var name = proc.ProcessName + ".exe";
                        if (SystemProtected.Contains(name)) continue;

                        if (_mode == "whitelist" && !_whitelist.Contains(name) && !WhitelistFallback.Contains(name))
                            proc.Kill();
                        else if (_mode == "blacklist" && _blacklist.Contains(name))
                            proc.Kill();
                    }
                    catch { /* 进程可能已退出 */ }
                    finally { proc.Dispose(); }
                }
            }
            catch { /* 忽略轮询中的异常 */ }

            await Task.Delay(1000);
        }
    }

    /// <summary>通过 PID 终止进程</summary>
    private static void KillProcessById(uint pid)
    {
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            proc.Kill();
        }
        catch { /* 进程可能已退出或无法终止 */ }
    }

    /// <summary>获取当前运行进程快照（供状态上报用）</summary>
    public string[] GetRunningProcessSnapshot()
    {
        try
        {
            return Process.GetProcesses()
                .Take(100) // 限制数量，避免消息过大
                .Select(p =>
                {
                    try { return p.ProcessName + ".exe"; }
                    catch { return "unknown"; }
                    finally { p.Dispose(); }
                })
                .Distinct()
                .ToArray();
        }
        catch { return []; }
    }

    /// <summary>停止监控</summary>
    public void StopWatching()
    {
        try { _watcher?.Stop(); } catch { }
        _watcher?.Dispose();
        _watcher = null;
        Console.WriteLine("[ProcessGuard] 进程监控已停止");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopWatching();
    }
}
