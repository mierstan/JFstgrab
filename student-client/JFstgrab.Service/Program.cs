using System.Diagnostics;
using JFstgrab.Service;
using System.ServiceProcess;
using System.Text.Json;

/// <summary>
/// JFstgrab 学生端 — 程序入口
/// 
/// 用法:
///   (无参数)             以服务方式运行
///   --demo               Demo 演示（交互菜单）
///   --console            控制台调试（需手动连教师端）
///   --install            安装服务
///   --uninstall          卸载服务
///   --config <ip>        设置教师端地址并写入 config.json
///   --config <ip> <端口>  设置教师端地址+端口
///   --deploy <ip>        一键部署: 装服务 + 配地址 + 启动 (管理员)
///   --deploy <ip> <端口>   一键部署 + 指定端口
///   --status             查看当前配置
/// </summary>
static class Program
{
    const string ServiceName = "JFstgrabSvc";
    const string DisplayName = "JFstgrab Student Service";
    const string Description = "JFstgrab 机房智能管理系统 — 学生端后台服务";

    // config.json 路径
    static readonly string ConfigFile = Path.Combine(
        Path.GetDirectoryName(Environment.ProcessPath!) ?? ".",
        "config.json");

    static async Task Main(string[] args)
    {
        var arg = args.FirstOrDefault()?.ToLowerInvariant();

        switch (arg)
        {
            // ===== 一键部署 =====
            case "--deploy":
                await Deploy(args);
                break;

            // ===== 配置教师端地址 =====
            case "--config":
                Configure(args);
                break;

            // ===== 查看配置 =====
            case "--status":
                ShowStatus();
                break;

            // ===== 原有功能 =====
            case "--demo":
                try { await DemoMode.RunAsync(); } catch { }
                break;

            case "--console":
                await RunConsole(args);
                break;

            case "--install":
                ServiceInstaller.Install(ServiceName, DisplayName, Description);
                break;

            case "--uninstall":
                ServiceInstaller.Uninstall(ServiceName);
                break;

            default:
                ServiceBase.Run(new ServiceAdapter());
                break;
        }
    }

    // ================================================================
    //  --deploy: 一键部署
    // ================================================================
    static async Task Deploy(string[] args)
    {
        var teacherIp = args.ElementAtOrDefault(1) ?? "127.0.0.1";
        var teacherPort = int.TryParse(args.ElementAtOrDefault(2), out var p) ? p : 9452;

        if (!IsAdmin())
        {
            Console.WriteLine("[错误] 部署需要管理员权限，请以管理员身份运行。");
            return;
        }

        Console.WriteLine("============================================");
        Console.WriteLine("  JFstgrab 学生端 — 一键部署");
        Console.WriteLine("============================================");
        Console.WriteLine($"  教师端: {teacherIp}:{teacherPort}");
        Console.WriteLine($"  安装目录: {Path.GetDirectoryName(Environment.ProcessPath)}");
        Console.WriteLine();

        // 1. 写配置
        Console.Write("[1/4] 写入配置... ");
        SaveConfig(teacherIp, teacherPort);
        Console.WriteLine("完成");

        // 2. 停旧服务
        Console.Write("[2/4] 停止旧服务... ");
        try { Process.Start(new ProcessStartInfo("sc", $"stop {ServiceName}") { CreateNoWindow = true, UseShellExecute = false })?.WaitForExit(5000); } catch { }
        Console.WriteLine("完成");

        // 3. 装服务
        Console.Write("[3/4] 安装服务... ");
        try
        {
            ServiceInstaller.Install(ServiceName, DisplayName, Description);
            Console.WriteLine("完成");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"警告: {ex.Message}");
        }

        // 4. 启动
        Console.Write("[4/4] 启动服务... ");
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("sc", $"start {ServiceName}")
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true
            });
            proc?.WaitForExit(8000);
            var result = proc?.StandardOutput.ReadToEnd() ?? "";
            Console.WriteLine(result.Contains("FAIL") ? "失败，请查看事件日志" : "完成");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"失败: {ex.Message}");
        }

        Console.WriteLine();
        Console.WriteLine("部署完毕。学生端已开始运行。");
        Console.WriteLine($"教师端地址: ws://{teacherIp}:{teacherPort}");
        Console.WriteLine("验证命令: sc query JFstgrabSvc");

        await Task.CompletedTask;
    }

    // ================================================================
    //  --config: 设教师端地址
    // ================================================================
    static void Configure(string[] args)
    {
        var ip = args.ElementAtOrDefault(1);
        if (string.IsNullOrWhiteSpace(ip))
        {
            Console.WriteLine("用法: JFstgrab.Service.exe --config <教师端IP> [端口]");
            Console.WriteLine("示例: JFstgrab.Service.exe --config 192.168.1.100");
            Console.WriteLine("示例: JFstgrab.Service.exe --config 192.168.1.100 9452");
            return;
        }

        var port = int.TryParse(args.ElementAtOrDefault(2), out var p) ? p : 9452;

        SaveConfig(ip, port);
        // 同时写注册表（服务模式读注册表）
        SetRegistry("ServerAddress", ip);
        SetRegistry("ServerPort", port);

        Console.WriteLine($"教师端已设为: ws://{ip}:{port}");
        Console.WriteLine("学生端下次连教师端会使用这个地址。");
        Console.WriteLine("如果服务正在运行，重启服务后生效: sc stop JFstgrabSvc && sc start JFstgrabSvc");
    }

    // ================================================================
    //  --status: 看当前配置
    // ================================================================
    static void ShowStatus()
    {
        var ip = JFstgrabService.ServerAddress;
        var port = JFstgrabService.ServerPort;

        // 尝试从 config.json 读
        try
        {
            if (File.Exists(ConfigFile))
            {
                var json = File.ReadAllText(ConfigFile);
                var cfg = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
                if (cfg != null)
                {
                    if (cfg.TryGetValue("teacher_address", out var a)) ip = a.GetString() ?? ip;
                    if (cfg.TryGetValue("teacher_port", out var b) && b.TryGetInt32(out var pt)) port = pt;
                }
            }
        }
        catch { }

        Console.WriteLine("══════ JFstgrab 学生端 配置 ══════");
        Console.WriteLine($"  教师端地址:  ws://{ip}:{port}");
        Console.WriteLine($"  config.json: {ConfigFile}");
        Console.WriteLine($"  注册表:      HKLM\\SOFTWARE\\JFstgrab\\Config");
        Console.WriteLine();
        Console.WriteLine("  服务运行状态:");
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("sc", $"query {ServiceName}")
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true
            });
            proc?.WaitForExit(3000);
            Console.WriteLine("  " + (proc?.StandardOutput.ReadToEnd() ?? "无法查询"));
        }
        catch { Console.WriteLine("  无法查询（需要管理员权限）"); }
    }

    // ================================================================
    //  --console: 控制台调试
    // ================================================================
    static async Task RunConsole(string[] args)
    {
        var ip = args.ElementAtOrDefault(1);
        if (!string.IsNullOrWhiteSpace(ip))
        {
            JFstgrabService.ServerAddress = ip;
            if (int.TryParse(args.ElementAtOrDefault(2), out var p))
                JFstgrabService.ServerPort = p;
        }

        Console.WriteLine($"JFstgrab 学生端 — 控制台模式");
        Console.WriteLine($"连接: ws://{JFstgrabService.ServerAddress}:{JFstgrabService.ServerPort}");
        Console.WriteLine("按 Ctrl+C 停止");
        Console.WriteLine();

        using var svc = new JFstgrabService();
        await svc.StartAsync(CancellationToken.None);

        var exitEvent = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; exitEvent.Set(); };
        exitEvent.Wait();

        await svc.StopAsync(CancellationToken.None);
        Console.WriteLine("已停止。");
    }

    // ================================================================
    //  工具方法
    // ================================================================

    static bool IsAdmin()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(identity)
                .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    static void SaveConfig(string ip, int port)
    {
        var dir = Path.GetDirectoryName(ConfigFile)!;
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(new
        {
            teacher_address = ip,
            teacher_port = port
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ConfigFile, json);
        Console.WriteLine($"  配置已保存: {ConfigFile}");
    }

    static void SetRegistry(string name, object value)
    {
        try
        {
            var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(
                @"SOFTWARE\JFstgrab\Config");
            if (value is int i)
                key?.SetValue(name, i, Microsoft.Win32.RegistryValueKind.DWord);
            else
                key?.SetValue(name, value?.ToString());
            key?.Close();
        }
        catch { /* 没权限不报错 */ }
    }
}

/// <summary>将 JFstgrabService 包装为 Windows ServiceBase</summary>
internal class ServiceAdapter : ServiceBase
{
    private JFstgrabService? _service;

    public ServiceAdapter()
    {
        ServiceName = "JFstgrabSvc";
        CanStop = true;
        CanPauseAndContinue = false;
        AutoLog = true;
    }

    protected override void OnStart(string[] args)
    {
        _service = new JFstgrabService();
        _service.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    protected override void OnStop()
    {
        _service?.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        _service?.Dispose();
    }
}
