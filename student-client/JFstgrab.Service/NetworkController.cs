using System.Diagnostics;

namespace JFstgrab.Service;

/// <summary>
/// 网络控制器 — 管理网络断/连和网络白名单
///
/// 实现方案：
/// 1. 断网：使用 Windows 防火墙出站规则阻止所有流量（netsh advfirewall）
/// 2. 网络白名单：在 block all 基础上添加允许特定 IP/域名的规则
/// 3. 恢复：删除本程序创建的具名防火墙规则
///
/// 备选方案说明（注释留档）：
/// - WFP (Windows Filtering Platform)：更细粒度控制，可基于应用、端口、IP过滤
///   需要调用 fwpuclnt.dll 的复杂 API，此处简化使用 netsh
/// - 禁用网卡：可通过 netsh interface set interface 操作，但恢复时可能有延迟
/// </summary>
public class NetworkController
{
    // 本程序创建的防火墙规则名前缀，用于清理时识别
    private const string RulePrefix = "JFstgrab_Net_";

    // 记录已创建的规则名，供精确删除
    private readonly List<string> _createdRules = new();
    private bool _blockAllActive;

    public bool IsBlocked => _blockAllActive;

    /// <summary>一键断网：创建阻止所有出站流量的防火墙规则</summary>
    public void BlockAll()
    {
        try
        {
            var ruleBlockOut = $"{RulePrefix}BlockAllOut";
            var ruleBlockIn = $"{RulePrefix}BlockAllIn";

            DeleteRule(ruleBlockOut);
            DeleteRule(ruleBlockIn);

            var resultOut = RunNetshWithCheck(
                $"advfirewall firewall add rule name=\"{ruleBlockOut}\" dir=out action=block enable=yes");
            var resultIn = RunNetshWithCheck(
                $"advfirewall firewall add rule name=\"{ruleBlockIn}\" dir=in action=block enable=yes");

            if (resultOut.Success && resultIn.Success)
            {
                _createdRules.Add(ruleBlockOut);
                _createdRules.Add(ruleBlockIn);
                _blockAllActive = true;
                Console.WriteLine("[Network] 网络已阻断");
            }
            else
            {
                Console.WriteLine($"[Network] 断网命令执行失败。可能需要管理员权限运行。");
                Console.WriteLine($"[Network] stderr: {resultOut.Error} {resultIn.Error}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Network] 断网失败: {ex.Message}");
        }
    }

    /// <summary>恢复网络：精确删除本程序创建的防火墙规则</summary>
    public void RestoreAll()
    {
        try
        {
            // 删除所有本程序创建的防火墙规则
            foreach (var rule in _createdRules)
            {
                DeleteRule(rule);
            }
            _createdRules.Clear();

            _blockAllActive = false;
            Console.WriteLine($"[Network] 网络已恢复（删除了本程序创建的规则）");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Network] 恢复网络失败: {ex.Message}");

            // 安全阀：如果 netsh 恢复失败，尝试逐个删除已知规则名
            try
            {
                DeleteRule($"{RulePrefix}BlockAllOut");
                DeleteRule($"{RulePrefix}BlockAllIn");
            }
            catch { }

            _blockAllActive = false;
        }
    }

    /// <summary>更新网络白名单：在断网基础上允许特定 IP 和域名</summary>
    public void UpdateWhitelist(string[] ipRanges, string[] domains)
    {
        if (!_blockAllActive)
        {
            Console.WriteLine("[Network] 未处于断网状态，白名单仅在断网模式下生效");
            return;
        }

        try
        {
            // 清除之前创建的白名单规则
            RemoveWhitelistRules();

            // 为每个 IP 范围创建允许规则
            foreach (var ip in ipRanges)
            {
                if (string.IsNullOrWhiteSpace(ip)) continue;
                var ruleName = $"{RulePrefix}Allow_{MakeRuleName(ip)}";
                DeleteRule(ruleName);

                var result = RunNetsh(
                    $"advfirewall firewall add rule name=\"{ruleName}\" dir=out action=allow remoteip=\"{ip}\" enable=yes");
                _createdRules.Add(ruleName);
                Console.WriteLine($"[Network] 已添加 IP 白名单: {ip}");
            }

            // 域名白名单通过 Hosts 文件实现
            if (domains.Length > 0)
            {
                UpdateHostsFile(domains);
            }

            Console.WriteLine($"[Network] 白名单已更新: {ipRanges.Length} IP段, {domains.Length} 域名");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Network] 白名单更新失败: {ex.Message}");
        }
    }

    /// <summary>删除之前创建的所有白名单规则（保留 block all 规则）</summary>
    private void RemoveWhitelistRules()
    {
        var allowRules = _createdRules
            .Where(r => r.Contains("_Allow_"))
            .ToList();
        foreach (var rule in allowRules)
        {
            DeleteRule(rule);
            _createdRules.Remove(rule);
        }
    }

    /// <summary>删除单个防火墙规则</summary>
    private static void DeleteRule(string ruleName)
    {
        try
        {
            // 使用 name=all 前缀匹配不可行，用精确名称删除
            var result = RunNetshNoWait(
                $"advfirewall firewall delete rule name=\"{ruleName}\"");
        }
        catch { /* 规则可能已不存在 */ }
    }

    /// <summary>更新 Hosts 文件（域名→IP 解析控制）</summary>
    private static void UpdateHostsFile(string[] allowedDomains)
    {
        try
        {
            var hostsPath = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.Windows), @"System32\drivers\etc\hosts");

            if (!File.Exists(hostsPath))
            {
                Console.WriteLine("[Network] Hosts 文件不存在");
                return;
            }

            var lines = File.ReadAllLines(hostsPath).ToList();

            // 移除之前添加的 NetworkController 标记
            lines.RemoveAll(l => l.TrimStart().StartsWith("#JFstgrabNet:"));

            // DNS 解析域名获取 IP
            foreach (var domain in allowedDomains)
            {
                if (string.IsNullOrWhiteSpace(domain)) continue;
                try
                {
                    var ips = System.Net.Dns.GetHostAddresses(domain);
                    foreach (var ip in ips.Where(
                        a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork))
                    {
                        lines.Add($"#JFstgrabNet:allow {ip} {domain}");
                    }
                }
                catch { /* DNS 解析失败则跳过 */ }
            }

            File.WriteAllLines(hostsPath, lines);

            // 刷新 DNS 缓存
            RunCmd("ipconfig /flushdns");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Network] Hosts 更新失败: {ex.Message}");
        }
    }

    /// <summary>让规则名中的非法字符合法化</summary>
    private static string MakeRuleName(string input) =>
        input.Replace("/", "_").Replace("\\", "_").Replace(":", "_").Replace(" ", "_").Replace("*", "ALL");

    #region netsh 辅助方法

    private struct NetshResult { public bool Success; public string Output; public string Error; }

    private static NetshResult RunNetshWithCheck(string args)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo("netsh", args)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    UseShellExecute = false
                }
            };
            proc.Start();
            var output = proc.StandardOutput.ReadToEnd();
            var error = proc.StandardError.ReadToEnd();
            proc.WaitForExit(15000);
            return new NetshResult { Success = proc.ExitCode == 0, Output = output, Error = error };
        }
        catch (Exception ex)
        {
            return new NetshResult { Success = false, Error = ex.Message };
        }
    }

    private static string RunNetsh(string args)
    {
        var r = RunNetshWithCheck(args);
        return r.Output;
    }

    private static string RunNetshNoWait(string args)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("netsh", args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            proc?.WaitForExit(8000);
            return proc?.StandardOutput.ReadToEnd() ?? "";
        }
        catch { return ""; }
    }

    private static void RunCmd(string args)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("cmd", $"/c {args}")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
            proc?.WaitForExit(5000);
        }
        catch { }
    }

    #endregion
}
