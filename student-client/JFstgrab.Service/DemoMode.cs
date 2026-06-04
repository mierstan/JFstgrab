using System.Diagnostics;
using System.Text;
using System.Text.Json;
using JFstgrab.Common;

namespace JFstgrab.Service;

/// <summary>
/// Demo 演示模式 — 无需网络，直接驱动各管控模块，验证所有功能
/// 输入参数直接调用 VolumeController / ProcessGuard / NetworkController / WebsiteFilter 等
/// </summary>
public static class DemoMode
{
    private static VolumeController? _volumeCtrl;
    private static ProcessGuard? _processGuard;
    private static NetworkController? _networkCtrl;
    private static WebsiteFilter? _websiteFilter;
    private static RiskMonitor? _riskMonitor;
    private static LogDatabase? _logDb;

    private static string _appControlMode = "blacklist";
    private static bool _running;

    public static async Task RunAsync()
    {
        _running = true;
        Console.OutputEncoding = Encoding.UTF8;

        Console.WriteLine("╔══════════════════════════════════════════════╗");
        Console.WriteLine("║   JFstgrab 学生端 Demo 演示模式 (本地直调)  ║");
        Console.WriteLine("║   无网络依赖，直接驱动底层管控模块           ║");
        Console.WriteLine("╚══════════════════════════════════════════════╝");
        Console.WriteLine();

        // 初始化核心模块
        _volumeCtrl = new VolumeController();
        _processGuard = new ProcessGuard();
        _networkCtrl = new NetworkController();
        _websiteFilter = new WebsiteFilter();
        _riskMonitor = new RiskMonitor();
        _logDb = new LogDatabase();
        _logDb.Initialize();

        // 设置默认模式
        _processGuard.SetMode("blacklist");

        // 启动音量守护（持续强制拉回，学生手动改不回来）
        _volumeCtrl.StartGuard();

        // 启动进程监控和风险监测
        Console.WriteLine("初始化各模块...");
        try { _processGuard.StartWatching(); } catch (Exception ex) { Console.WriteLine($"  [进程监控] 启动失败: {ex.Message} (降级为轮询)"); }
        try
        {
            _riskMonitor.OnRiskDetected += alert =>
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[!!!告警] [{alert.Severity}] {alert.MachineName}: {alert.Behavior}");
                Console.ResetColor();
                _logDb.LogRiskAlertAsync(alert);
            };
            _riskMonitor.Start();
        }
        catch (Exception ex) { Console.WriteLine($"  [风险监测] 启动失败: {ex.Message}"); }

        Console.WriteLine($"  [音量控制] 当前音量: {_volumeCtrl.GetCurrentVolume() * 100:F0}%, 静音: {_volumeCtrl.IsMuted()}");
        Console.WriteLine($"  [进程管控] 模式: 黑名单");
        Console.WriteLine($"  [网络控制] 状态: 正常");
        Console.WriteLine($"  [日志系统] 数据库就绪");
        Console.WriteLine();
        Console.WriteLine("所有模块初始化完成。输入指令测试功能。");
        Console.WriteLine();

        await RunConsoleMenu();

        // 清理
        _volumeCtrl.StopGuard();
        _processGuard.StopWatching();
        _riskMonitor.Stop();
        _networkCtrl.RestoreAll();
        _websiteFilter.Remove();
        _logDb.Dispose();
    }

    private static async Task RunConsoleMenu()
    {
        PrintMenu();

        while (_running)
        {
            Console.Write("\n> ");
            var input = Console.ReadLine()?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(input)) continue;

            switch (input)
            {
                case "?":
                case "h":
                case "help": PrintMenu(); break;

                case "1": await Cmd_SetVolume(); break;
                case "2": Cmd_ToggleMute(); break;
                case "3": Cmd_SetAppMode(); break;
                case "4": Cmd_UpdateBlacklist(); break;
                case "5": Cmd_UpdateWhitelist(); break;
                case "6": Cmd_BlockNetwork(); break;
                case "7": Cmd_RestoreNetwork(); break;
                case "8": Cmd_WebsiteFilter(); break;
                case "9": Cmd_LockScreen(); break;
                case "r": Cmd_RequestStatus(); break;
                case "s": Cmd_ShowProcesses(); break;
                case "custom": Cmd_CustomCommand(); break;
                case "q": _running = false; Console.WriteLine("退出 Demo 模式。"); return;
                default: Console.WriteLine($"未知命令: {input}，输入 ? 查看菜单"); break;
            }
        }
    }

    // ================================================================
    //  命令实现 — 直接调用底层 C# 模块方法
    // ================================================================

    /// <summary>1. 设置音量</summary>
    private static async Task Cmd_SetVolume()
    {
        Console.Write("音量级别 (0-100): ");
        var s = Console.ReadLine();
        if (!float.TryParse(s, out var v) || v < 0 || v > 100) { Console.WriteLine("无效输入"); return; }

        var level = v / 100f;
        Console.Write("最大音量限制 (默认80): ");
        var sm = Console.ReadLine();
        float maxLevel = 80;
        if (float.TryParse(sm, out var mv) && mv >= 0 && mv <= 100) maxLevel = mv;

        _volumeCtrl!.ApplyMaxVolume(maxLevel / 100f);
        _volumeCtrl.SetVolume(level);
        await _logDb!.LogAsync("demo", "info", $"音量已设置为 {v}%, 上限 {maxLevel}%");
        Console.WriteLine($"  OK: 音量={v}%, 上限={maxLevel}% (实际: {_volumeCtrl.GetCurrentVolume() * 100:F0}%)");
    }

    /// <summary>2. 静音切换</summary>
    private static void Cmd_ToggleMute()
    {
        var muted = _volumeCtrl!.IsMuted();
        _volumeCtrl.SetMute(!muted);
        Console.WriteLine($"  OK: 已{(muted ? "取消静音" : "静音")}");
    }

    /// <summary>3. 切换黑/白名单模式</summary>
    private static void Cmd_SetAppMode()
    {
        _appControlMode = _appControlMode == "blacklist" ? "whitelist" : "blacklist";
        _processGuard!.SetMode(_appControlMode);
        Console.WriteLine($"  OK: 已切换为 {(_appControlMode == "blacklist" ? "黑名单" : "白名单")} 模式");
        if (_appControlMode == "whitelist")
            Console.WriteLine("  [注意] 白名单模式下，非白名单内的程序将被立即终止");
    }

    /// <summary>4. 更新黑名单</summary>
    private static void Cmd_UpdateBlacklist()
    {
        Console.Write("进程名列表 (逗号分隔，如: notepad.exe,calc.exe): ");
        var input = Console.ReadLine();
        var entries = (input ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        if (entries.Length == 0) { Console.WriteLine("未输入进程名"); return; }

        _processGuard!.UpdateBlacklist(entries);
        Console.WriteLine($"  OK: 黑名单已更新 ({entries.Length} 项): {string.Join(", ", entries)}");
        Console.WriteLine("  [测试] 你可以手动启动上述程序，看看是否被终止");
        Console.WriteLine("  [提示] 输入 s 查看当前运行的进程");
    }

    /// <summary>5. 更新白名单</summary>
    private static void Cmd_UpdateWhitelist()
    {
        Console.Write("进程名列表 (逗号分隔): ");
        var input = Console.ReadLine();
        var entries = (input ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        if (entries.Length == 0) { Console.WriteLine("未输入进程名"); return; }

        _processGuard!.UpdateWhitelist(entries);
        Console.WriteLine($"  OK: 白名单已更新 ({entries.Length} 项): {string.Join(", ", entries)}");
        Console.WriteLine("  [注意] 请先切换到白名单模式(菜单3)才能生效");
    }

    /// <summary>6. 一键断网</summary>
    private static void Cmd_BlockNetwork()
    {
        _networkCtrl!.BlockAll();
        Console.WriteLine("  OK: 已创建出站阻止防火墙规则");
        Console.WriteLine("  [测试] 打开浏览器或 ping 任意地址，应该无法访问");
    }

    /// <summary>7. 恢复网络</summary>
    private static void Cmd_RestoreNetwork()
    {
        _networkCtrl!.RestoreAll();
        Console.WriteLine("  OK: 网络已恢复");
    }

    /// <summary>8. 下发网站过滤</summary>
    private static void Cmd_WebsiteFilter()
    {
        Console.Write("过滤模式 (blacklist / whitelist): ");
        var mode = Console.ReadLine()?.Trim().ToLower();
        if (mode != "blacklist" && mode != "whitelist") { Console.WriteLine("无效模式"); return; }

        Console.Write("域名列表 (逗号分隔，如: example.com,test.com): ");
        var input = Console.ReadLine();
        var urls = (input ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        if (urls.Length == 0) { Console.WriteLine("未输入域名"); return; }

        _websiteFilter!.Apply(new WebsiteFilterParams { Mode = mode, Urls = urls });
        Console.WriteLine($"  OK: 网站过滤已应用 ({urls.Length} 个域名)");
        Console.WriteLine("  [测试] 检查 hosts 文件: %windir%\\System32\\drivers\\etc\\hosts");
        Console.WriteLine("  [撤销] 重新菜单8输入 none 或重启自动恢复");
    }

    /// <summary>9. 锁屏</summary>
    private static void Cmd_LockScreen()
    {
        Console.WriteLine("  正在锁屏 (3秒后执行)...");
        Task.Delay(3000).ContinueWith(_ => NativeMethods.LockWorkStation());
    }

    /// <summary>r. 请求状态上报</summary>
    private static void Cmd_RequestStatus()
    {
        var vol = _volumeCtrl!.GetCurrentVolume();
        var muted = _volumeCtrl.IsMuted();
        var blocked = _networkCtrl!.IsBlocked;

        Console.WriteLine("══════ 当前状态 ══════");
        Console.WriteLine($"  机器名:     {Environment.MachineName}");
        Console.WriteLine($"  OS版本:     {Environment.OSVersion.VersionString}");
        Console.WriteLine($"  当前音量:   {vol * 100:F0}% {(muted ? "(已静音)" : "")}");
        Console.WriteLine($"  管控模式:   {(_appControlMode == "blacklist" ? "黑名单" : "白名单")}");
        Console.WriteLine($"  网络状态:   {(blocked ? "已断网" : "正常")}");
        Console.WriteLine($"  运行进程:   {Process.GetProcesses().Length} 个");
        Console.WriteLine($"  日志条目:   见 %ProgramData%\\JFstgrab\\jfstgrab_log.db");
        Console.WriteLine("══════════════════════");
    }

    /// <summary>s. 显示进程</summary>
    private static void Cmd_ShowProcesses()
    {
        try
        {
            Console.WriteLine("当前运行进程 (前 30 个):");
            var procs = Process.GetProcesses()
                .OrderByDescending(p => { try { return p.WorkingSet64; } catch { return 0L; } })
                .Take(30);
            foreach (var p in procs)
            {
                string name;
                long mem;
                try { name = p.ProcessName; mem = p.WorkingSet64 / 1024 / 1024; p.Dispose(); }
                catch { continue; }
                Console.WriteLine($"  {name,-35} {mem,6} MB");
            }
        }
        catch (Exception ex) { Console.WriteLine($"  错误: {ex.Message}"); }
    }

    /// <summary>custom. 自定义命令</summary>
    private static void Cmd_CustomCommand()
    {
        Console.Write("自定义命令 (cmd 参数): ");
        var cmd = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(cmd)) return;

        try
        {
            using var proc = Process.Start(new ProcessStartInfo("cmd", $"/c {cmd}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                UseShellExecute = false
            });
            if (proc == null) { Console.WriteLine("无法创建进程"); return; }
            proc.WaitForExit(10000);
            var output = proc.StandardOutput.ReadToEnd();
            var error = proc.StandardError.ReadToEnd();
            Console.WriteLine($"  退出码: {proc.ExitCode}");
            if (!string.IsNullOrWhiteSpace(output)) Console.WriteLine(output);
            if (!string.IsNullOrWhiteSpace(error)) Console.WriteLine("  [stderr] " + error);
        }
        catch (Exception ex) { Console.WriteLine($"  错误: {ex.Message}"); }
    }

    // ================================================================
    //  UI
    // ================================================================

    private static void PrintMenu()
    {
        Console.WriteLine("═══════ Demo 命令菜单 ═══════");
        Console.WriteLine(" [音量]  1.设置音量  2.静音切换");
        Console.WriteLine(" [进程]  3.切换黑/白名单  4.更新黑名单  5.更新白名单");
        Console.WriteLine(" [网络]  6.一键断网  7.恢复网络  8.下发网站过滤");
        Console.WriteLine(" [系统]  9.锁屏");
        Console.WriteLine(" [查看]  r.状态  s.进程列表");
        Console.WriteLine(" [其他]  custom.自定义命令  q.退出  ?/help.菜单");
        Console.WriteLine();
    }
}
