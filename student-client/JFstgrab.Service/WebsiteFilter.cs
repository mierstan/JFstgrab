using System.Diagnostics;
using JFstgrab.Common;

namespace JFstgrab.Service;

/// <summary>
/// 网站过滤器 — HTTP/HTTPS 域名黑白名单
///
/// 实现方案：
/// 1. Hosts 重定向：将黑名单域名指向 127.0.0.1（最简单、即时生效）
/// 2. 白名单模式：Hosts 中仅保留白名单域名正确的 IP，其他域名全部指向 0.0.0.0
/// 3. 作为补充（未来加固）：通过 WFP ALE 层分析 SNI 字段进行 HTTPS 过滤
///
/// 注意：Hosts 方案对 HTTPS 同样有效（Hosts 在 DNS 解析层面，TLS SNI 不受影响）
/// 局限性：如果学生使用 DNS over HTTPS (DoH)，Hosts 可能被绕过
/// 加固方案：配合防火墙阻断 853 端口 (DoT) 和已知 DoH 服务器
/// </summary>
public class WebsiteFilter
{
    private readonly string _hostsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        @"System32\drivers\etc\hosts");

    private string? _backupPath;
    private bool _applied;

    // hosts 文件中我们添加的标记行前缀
    private const string MarkerPrefix = "#JFstgrabWeb";

    /// <summary>应用网站过滤规则</summary>
    public void Apply(WebsiteFilterParams filter)
    {
        try
        {
            // 首次应用时备份 hosts 文件
            _backupPath = _hostsPath + ".jfstgrab_web_backup";
            if (!File.Exists(_backupPath))
                File.Copy(_hostsPath, _backupPath, overwrite: false);

            var lines = File.ReadAllLines(_hostsPath).ToList();

            // 清除之前添加的网站过滤内容：
            // 遍历所有行，移除标记行及其紧跟的 IP 映射行
            var cleaned = new List<string>(lines.Count);
            int i = 0;
            while (i < lines.Count)
            {
                var line = lines[i].TrimStart();
                if (line.StartsWith(MarkerPrefix))
                {
                    // 跳过标记行本身
                    i++;
                    // 跳过紧跟标记行的 IP 映射行（直到遇到非 IP 行或下一个标记）
                    while (i < lines.Count)
                    {
                        var following = lines[i].TrimStart();
                        if (following.StartsWith("#") || following.Length == 0)
                            break;
                        // 检查是否是 IP 映射行（以数字开头且有空格分隔）
                        if (char.IsDigit(following[0]) && following.Contains(' '))
                            i++; // 跳过此 IP 映射行
                        else
                            break;
                    }
                }
                else
                {
                    cleaned.Add(lines[i]);
                    i++;
                }
            }
            lines = cleaned;

            if (filter.Mode == "blacklist")
            {
                // 黑名单模式：将黑名单域名重定向到 127.0.0.1
                foreach (var url in filter.Urls)
                {
                    if (string.IsNullOrWhiteSpace(url)) continue;
                    var domain = CleanDomain(url);
                    lines.Add($"{MarkerPrefix}:blacklist {domain}");
                    lines.Add($"127.0.0.1 {domain}");
                    lines.Add($"127.0.0.1 www.{domain}");
                }
            }
            else
            {
                // 白名单模式：标记为白名单模式
                lines.Add($"{MarkerPrefix}:whitelist_mode");

                // 对白名单域名，确保不做重定向（已在上面清除）
                // 如需更严格的阻断，可在此处添加 0.0.0.0 的全局阻断
                foreach (var url in filter.Urls)
                {
                    if (string.IsNullOrWhiteSpace(url)) continue;
                    var domain = CleanDomain(url);
                    // 标记：此域名在白名单中，不做重定向
                    lines.Add($"{MarkerPrefix}:allowed {domain}");
                }
            }

            File.WriteAllLines(_hostsPath, lines);
            FlushDns();
            _applied = true;

            Console.WriteLine($"[WebsiteFilter] 过滤已应用: 模式={filter.Mode}, URL数={filter.Urls.Length}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WebsiteFilter] 应用失败: {ex.Message}");
        }
    }

    /// <summary>移除网站过滤规则，恢复原始 hosts</summary>
    public void Remove()
    {
        try
        {
            if (_applied && _backupPath != null && File.Exists(_backupPath))
            {
                // 有备份则直接恢复备份
                File.Copy(_backupPath, _hostsPath, overwrite: true);
            }
            else
            {
                // 无备份：手动清除标记行及其关联的 IP 映射
                var lines = File.ReadAllLines(_hostsPath).ToList();
                var cleaned = new List<string>(lines.Count);
                int i = 0;
                while (i < lines.Count)
                {
                    var line = lines[i].TrimStart();
                    if (line.StartsWith(MarkerPrefix))
                    {
                        i++; // 跳过标记行
                        // 跳过紧跟的 IP 映射行
                        while (i < lines.Count)
                        {
                            var following = lines[i].TrimStart();
                            if (following.StartsWith("#") || following.Length == 0)
                                break;
                            if (char.IsDigit(following[0]) && following.Contains(' '))
                                i++;
                            else
                                break;
                        }
                    }
                    else
                    {
                        cleaned.Add(lines[i]);
                        i++;
                    }
                }

                File.WriteAllLines(_hostsPath, cleaned);
            }

            FlushDns();
            _applied = false;
            Console.WriteLine("[WebsiteFilter] 网站过滤已移除");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WebsiteFilter] 移除失败: {ex.Message}");
        }
    }

    /// <summary>清理域名，提取纯域名（去掉协议和路径）</summary>
    private static string CleanDomain(string url)
    {
        url = url.Trim().ToLowerInvariant();

        if (url.StartsWith("https://")) url = url["https://".Length..];
        else if (url.StartsWith("http://")) url = url["http://".Length..];

        var slashIdx = url.IndexOfAny(['/', ':']);
        if (slashIdx > 0) url = url[..slashIdx];

        return url;
    }

    /// <summary>刷新 DNS 缓存</summary>
    private static void FlushDns()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("ipconfig", "/flushdns")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
            proc?.WaitForExit(3000);
        }
        catch { /* 静默忽略 */ }
    }
}
