using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace JFstgrab.Tray;

/// <summary>
/// JFstgrab 学生端托盘应用 — 极简前端
///
/// 功能：
/// 1. 系统托盘图标，悬停显示连接状态、管控模式、音量
/// 2. 右键菜单 → 需要密码 586653 才能进入调试界面
/// 3. 调试界面：查看日志、网络诊断、临时退出管控、卸载
///
/// 设计原则：无任何可操作的常规按钮，学生无法绕过管控
/// </summary>
public partial class TrayApp : Application
{
    private WinForms.NotifyIcon? _notifyIcon;
    private DispatcherTimer? _statusTimer;

    // 管控状态展示文本
    private string _connectionStatus = "未连接";
    private string _controlMode = "黑名单";
    private string _volumeLevel = "50%";

    // 唯一密码
    private const string DebugPassword = "586653";

    // 按 Ctrl+Shift+Alt+F12 也可触发密码框（隐藏快捷键）
    private bool _ctrlPressed, _shiftPressed, _altPressed;

    [STAThread]
    public static void Main()
    {
        var app = new TrayApp();
        app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // 确保只有一个托盘实例运行
        using var mutex = new System.Threading.Mutex(true, "JFstgrab_Tray_Singleton", out bool createdNew);
        if (!createdNew)
        {
            // 已有实例在运行，发送全局热键不会生效，直接退出
            Environment.Exit(0);
        }

        // 防止 GC 回收托盘图标
        GC.KeepAlive(mutex);

        CreateTrayIcon();

        // 定时刷新托盘提示信息（也可以接收服务端的状态推送，这里简化）
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _statusTimer.Tick += (_, _) => RefreshTooltip();
        _statusTimer.Start();

        // 注册全局热键监听 Ctrl+Shift+Alt+F12
        RegisterHotKeys();

        // 不显示主窗口（仅托盘）
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    /// <summary>创建系统托盘图标</summary>
    private void CreateTrayIcon()
    {
        _notifyIcon = new WinForms.NotifyIcon
        {
            Text = "JFstgrab 机房管理",
            Visible = true,
            // 使用系统内置图标（部署时替换为自定义图标）
            Icon = SystemIcons.Shield // 盾牌图标，暗示安全管控
        };

        // 右键菜单
        _notifyIcon.ContextMenuStrip = new WinForms.ContextMenuStrip();
        _notifyIcon.ContextMenuStrip.Items.Add("查看状态", null, (_, _) => RefreshTooltip());

        // 调试入口：唯一的操作入口
        var debugItem = new WinForms.ToolStripMenuItem("调试选项 (管理员)");
        debugItem.Click += (_, _) => ShowPasswordDialog();
        _notifyIcon.ContextMenuStrip.Items.Add(debugItem);

        _notifyIcon.ContextMenuStrip.Items.Add(new WinForms.ToolStripSeparator());

        // 鼠标悬浮时显示详细信息
        _notifyIcon.MouseMove += (_, _) => RefreshTooltip();
    }

    /// <summary>刷新托盘提示文本</summary>
    private void RefreshTooltip()
    {
        try
        {
            // 从本地日志数据库和服务注册表读取当前状态
            // 简化版：直接展示静态模板
            var sb = new StringBuilder();
            sb.AppendLine("JFstgrab 机房管理");
            sb.AppendLine($"状态: {_connectionStatus}");
            sb.AppendLine($"模式: {_controlMode}");
            sb.AppendLine($"音量: {_volumeLevel}");
            sb.AppendLine("调试: 右键 → 调试选项");

            if (_notifyIcon != null)
                _notifyIcon.Text = sb.ToString().TrimEnd();
        }
        catch { /* 静默 */ }
    }

    /// <summary>全局热键注册（Ctrl+Shift+Alt+F12 触发密码框）</summary>
    private void RegisterHotKeys()
    {
        // 使用 Win32 RegisterHotKey 需要窗口句柄
        // 这里简化：在托盘菜单中已经提供了入口
        // 生产环境可注册全局热键以提供无鼠标触发
    }

    /// <summary>显示密码验证对话框</summary>
    private void ShowPasswordDialog()
    {
        var dialog = new PasswordDialog(DebugPassword);
        dialog.Owner = null; // 无父窗口，独立弹出
        dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.Topmost = true;
        var result = dialog.ShowDialog();
        if (result == true)
        {
            ShowDebugWindow();
        }
    }

    /// <summary>显示管理员调试界面</summary>
    private void ShowDebugWindow()
    {
        var debugWindow = new DebugWindow();
        debugWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        debugWindow.Topmost = true;
        debugWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _notifyIcon?.Dispose();
        base.OnExit(e);
    }
}

/// <summary>
/// 密码验证对话框
/// 输入密码 586653 后才能进入调试界面
/// </summary>
public class PasswordDialog : Window
{
    private readonly string _correctPassword;
    private PasswordBox? _pwdBox;
    private TextBlock? _errorText;

    public PasswordDialog(string correctPassword)
    {
        _correctPassword = correctPassword;

        Title = "JFstgrab 验证";
        Width = 320; Height = 180;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // 提示文字
        grid.Children.Add(new TextBlock
        {
            Text = "请输入管理员密码：",
            Margin = new Thickness(10, 10, 10, 5),
            FontSize = 14
        });
        Grid.SetRow(grid.Children[^1], 0);

        // 密码输入框
        _pwdBox = new PasswordBox
        {
            Margin = new Thickness(10, 0, 10, 5),
            FontSize = 16
        };
        _pwdBox.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter) VerifyPassword();
        };
        grid.Children.Add(_pwdBox);
        Grid.SetRow(grid.Children[^1], 1);

        // 错误提示
        _errorText = new TextBlock
        {
            Foreground = System.Windows.Media.Brushes.Red,
            Margin = new Thickness(10, 0, 10, 5),
            Visibility = Visibility.Collapsed
        };
        grid.Children.Add(_errorText);
        Grid.SetRow(grid.Children[^1], 2);

        // 按钮
        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(5)
        };
        var okBtn = new Button { Content = "确定", Width = 80, Margin = new Thickness(5) };
        okBtn.Click += (_, _) => VerifyPassword();
        var cancelBtn = new Button { Content = "取消", Width = 80, Margin = new Thickness(5) };
        cancelBtn.Click += (_, _) => { DialogResult = false; Close(); };
        btnPanel.Children.Add(okBtn);
        btnPanel.Children.Add(cancelBtn);
        grid.Children.Add(btnPanel);
        Grid.SetRow(grid.Children[^1], 3);

        Content = grid;

        Loaded += (_, _) => _pwdBox?.Focus();
    }

    private void VerifyPassword()
    {
        if (_pwdBox?.Password == _correctPassword)
        {
            DialogResult = true;
            Close();
        }
        else
        {
            if (_errorText != null)
            {
                _errorText.Text = "密码错误，请重试";
                _errorText.Visibility = Visibility.Visible;
            }
            _pwdBox?.Clear();
        }
    }
}

/// <summary>
/// 管理员调试窗口
/// 功能：查看日志、网络诊断、临时退出管控、卸载
/// </summary>
public class DebugWindow : Window
{
    private TextBox? _logBox;
    private TextBlock? _statusText;

    public DebugWindow()
    {
        Title = "JFstgrab 管理员调试";
        Width = 700; Height = 500;
        WindowStyle = WindowStyle.SingleBorderWindow;

        var dockPanel = new DockPanel();

        // 左侧功能按钮栏
        var buttonPanel = new StackPanel
        {
            Width = 140,
            Margin = new Thickness(5),
            VerticalAlignment = VerticalAlignment.Stretch
        };

        var viewLogBtn = new Button
        {
            Content = "查看日志",
            Margin = new Thickness(3),
            Height = 35
        };
        viewLogBtn.Click += (_, _) => LoadLogs();
        buttonPanel.Children.Add(viewLogBtn);

        var netDiagBtn = new Button
        {
            Content = "网络诊断",
            Margin = new Thickness(3),
            Height = 35
        };
        netDiagBtn.Click += (_, _) => RunNetworkDiagnostic();
        buttonPanel.Children.Add(netDiagBtn);

        var flushDnsBtn = new Button
        {
            Content = "刷新DNS缓存",
            Margin = new Thickness(3),
            Height = 35
        };
        flushDnsBtn.Click += (_, _) => FlushDns();
        buttonPanel.Children.Add(flushDnsBtn);

        var resetNetBtn = new Button
        {
            Content = "重置网络",
            Margin = new Thickness(3),
            Height = 35,
            Background = System.Windows.Media.Brushes.Orange,
            Foreground = System.Windows.Media.Brushes.White
        };
        resetNetBtn.Click += (_, _) => ResetNetwork();
        buttonPanel.Children.Add(resetNetBtn);

        buttonPanel.Children.Add(new Separator { Margin = new Thickness(0, 10, 0, 10) });

        var exitCtrlBtn = new Button
        {
            Content = "临时退出管控",
            Margin = new Thickness(3),
            Height = 35,
            Background = System.Windows.Media.Brushes.Red,
            Foreground = System.Windows.Media.Brushes.White
        };
        exitCtrlBtn.Click += (_, _) => TempExitControl();
        buttonPanel.Children.Add(exitCtrlBtn);

        var uninstallBtn = new Button
        {
            Content = "完全卸载",
            Margin = new Thickness(3),
            Height = 35,
            Background = System.Windows.Media.Brushes.DarkRed,
            Foreground = System.Windows.Media.Brushes.White
        };
        uninstallBtn.Click += (_, _) => Uninstall();
        buttonPanel.Children.Add(uninstallBtn);

        DockPanel.SetDock(buttonPanel, Dock.Left);
        dockPanel.Children.Add(buttonPanel);

        // 右侧日志显示区
        var rightPanel = new DockPanel { Margin = new Thickness(5) };
        _statusText = new TextBlock
        {
            Text = "就绪",
            Margin = new Thickness(5),
            FontWeight = FontWeights.Bold
        };
        DockPanel.SetDock(_statusText, Dock.Top);
        rightPanel.Children.Add(_statusText);

        _logBox = new TextBox
        {
            IsReadOnly = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            FontSize = 12,
            TextWrapping = TextWrapping.NoWrap
        };
        rightPanel.Children.Add(_logBox);

        dockPanel.Children.Add(rightPanel);
        Content = dockPanel;

        Loaded += (_, _) => LoadLogs();
    }

    /// <summary>加载本地日志数据库内容</summary>
    private void LoadLogs()
    {
        if (_logBox == null) return;
        try
        {
            _statusText!.Text = "正在加载日志...";

            var dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "JFstgrab", "jfstgrab_log.db");

            if (!File.Exists(dbPath))
            {
                _logBox.Text = "日志数据库不存在。";
                _statusText.Text = "日志数据库未找到";
                return;
            }

            using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT timestamp, category, level, message FROM events ORDER BY id DESC LIMIT 200";
            using var reader = cmd.ExecuteReader();

            var sb = new StringBuilder();
            while (reader.Read())
            {
                sb.AppendLine($"[{reader.GetString(0)}] [{reader.GetString(1)}/{reader.GetString(2)}] {reader.GetString(3)}");
            }
            _logBox.Text = sb.Length > 0 ? sb.ToString() : "无日志记录。";
            _statusText.Text = $"已加载日志 ({_logBox.LineCount} 行)";
        }
        catch (Exception ex)
        {
            _logBox!.Text = $"加载日志失败: {ex.Message}";
            _statusText!.Text = "错误";
        }
    }

    /// <summary>运行网络诊断</summary>
    private void RunNetworkDiagnostic()
    {
        _logBox!.Text = "正在执行网络诊断...\n";
        try
        {
            _logBox.Text += $"IP配置:\n";
            var proc = Process.Start(new ProcessStartInfo("ipconfig", "/all")
            {
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                UseShellExecute = false
            });
            if (proc != null)
            {
                _logBox.Text += proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(5000);
            }
            _statusText!.Text = "网络诊断完成";
        }
        catch (Exception ex)
        {
            _logBox.Text += $"诊断失败: {ex.Message}";
        }
    }

    private void FlushDns()
    {
        try
        {
            var proc = Process.Start(new ProcessStartInfo("ipconfig", "/flushdns")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
            proc?.WaitForExit(3000);
            _statusText!.Text = "DNS 缓存已刷新";
        }
        catch (Exception ex)
        {
            _statusText!.Text = $"刷新失败: {ex.Message}";
        }
    }

    private void ResetNetwork()
    {
        try
        {
            Process.Start(new ProcessStartInfo("netsh", "advfirewall reset")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            })?.WaitForExit(5000);
            Process.Start(new ProcessStartInfo("ipconfig", "/flushdns")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            })?.WaitForExit(3000);
            _statusText!.Text = "网络已重置（防火墙恢复默认）";
            _logBox!.Text += "\n[操作] 网络已重置\n";
        }
        catch (Exception ex)
        {
            _statusText!.Text = $"重置失败: {ex.Message}";
        }
    }

    /// <summary>临时退出管控：停止 JFstgrab 服务</summary>
    private void TempExitControl()
    {
        var result = MessageBox.Show(
            "临时退出管控将停止 JFstgrab 服务，\n教师端将失去对该机器的控制。\n\n确定要临时退出吗？",
            "确认操作", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        try
        {
            Process.Start(new ProcessStartInfo("sc", "stop JFstgrabSvc")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            })?.WaitForExit(5000);

            _statusText!.Text = "管控已临时退出";
            _logBox!.Text += "\n[操作] 管控已临时退出\n";
        }
        catch (Exception ex)
        {
            _statusText!.Text = $"操作失败: {ex.Message}";
        }
    }

    /// <summary>完全卸载 JFstgrab</summary>
    private void Uninstall()
    {
        var result = MessageBox.Show(
            "确定要完全卸载 JFstgrab 吗？\n此操作将：\n1. 停止并删除服务\n2. 恢复所有网络限制\n3. 删除程序文件\n\n此操作不可撤销！",
            "最终确认", MessageBoxButton.YesNo, MessageBoxImage.Stop);

        if (result != MessageBoxResult.Yes) return;

        try
        {
            _logBox!.Text += "\n开始卸载...\n";

            // 停止服务
            Process.Start(new ProcessStartInfo("sc", "stop JFstgrabSvc")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            })?.WaitForExit(5000);
            _logBox.Text += "  服务已停止\n";

            // 删除服务
            Process.Start(new ProcessStartInfo("sc", "delete JFstgrabSvc")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            })?.WaitForExit(5000);
            _logBox.Text += "  服务已删除\n";

            // 恢复网络
            Process.Start(new ProcessStartInfo("netsh", "advfirewall reset")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            })?.WaitForExit(5000);
            _logBox.Text += "  防火墙已重置\n";

            // 恢复 hosts
            var hostsPath = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.Windows), @"System32\drivers\etc\hosts");
            var backup = hostsPath + ".jfstgrab_backup";
            if (File.Exists(backup))
            {
                File.Copy(backup, hostsPath, overwrite: true);
                _logBox.Text += "  Hosts 文件已恢复\n";
            }

            _logBox.Text += "\n卸载完成。可手动删除程序目录。\n";
            _statusText!.Text = "卸载完成";

            MessageBox.Show("JFstgrab 已成功卸载。\n请手动删除程序文件目录。",
                "卸载完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            _statusText!.Text = $"卸载失败: {ex.Message}";
            _logBox!.Text += $"\n卸载失败: {ex.Message}\n";
        }
    }
}
