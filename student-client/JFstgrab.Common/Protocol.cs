using System.Text.Json;
using System.Text.Json.Serialization;

namespace JFstgrab.Common;

/// <summary>
/// JFstgrab 通信协议 — 统一定义所有指令类型和数据结构
/// </summary>

#region 指令类型常量

/// <summary>学生端 → 教师端 指令类型</summary>
public static class StudentCommands
{
    public const string Register = "register";           // 注册/上线
    public const string Heartbeat = "heartbeat";          // 心跳
    public const string StatusReport = "status_report";   // 状态上报
    public const string RiskAlert = "risk_alert";         // 风险告警
    public const string Ack = "ack";                      // 确认响应
}

/// <summary>教师端 → 学生端 指令类型</summary>
public static class TeacherCommands
{
    public const string RegisterAck = "register_ack";         // 注册确认
    public const string SetVolume = "set_volume";             // 设置音量
    public const string Mute = "mute";                        // 静音/取消静音
    public const string SetAppControlMode = "set_app_control_mode";  // 切换黑/白名单模式
    public const string UpdateAppBlacklist = "update_app_blacklist";  // 更新程序黑名单
    public const string UpdateAppWhitelist = "update_app_whitelist";  // 更新程序白名单
    public const string BlockNetwork = "block_network";       // 断网
    public const string RestoreNetwork = "restore_network";   // 恢复网络
    public const string UpdateNetworkWhitelist = "update_network_whitelist"; // 更新网络白名单
    public const string UpdateWebsiteFilter = "update_website_filter";       // 更新网站过滤列表
    public const string LockScreen = "lock_screen";           // 锁屏
    public const string Restart = "restart";                  // 重启
    public const string Shutdown = "shutdown";                // 关机
    public const string Uninstall = "uninstall";              // 卸载
    public const string CustomCommand = "custom_command";     // 自定义命令
    public const string RequestStatus = "request_status";     // 请求状态上报
    public const string Screenshot = "screenshot";            // 请求截屏
}

#endregion

#region 消息模型

/// <summary>顶层消息封装</summary>
public class JfMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];

    [JsonPropertyName("timestamp")]
    public string Timestamp { get; set; } = DateTime.UtcNow.ToString("o");

    [JsonPropertyName("target")]
    public List<string>? Target { get; set; }

    [JsonPropertyName("source")]
    public string? Source { get; set; }

    [JsonPropertyName("params")]
    public JsonElement? Params { get; set; }

    /// <summary>反序列化 params 为指定类型</summary>
    public T? GetParams<T>() => Params.HasValue
        ? JsonSerializer.Deserialize<T>(Params.Value.GetRawText(), JsonContext.Default.Options)
        : default;

    /// <summary>创建一条消息</summary>
    public static JfMessage Create<T>(string type, T? param = default, string? source = null)
    {
        var msg = new JfMessage { Type = type, Source = source };
        if (param != null)
            msg.Params = JsonSerializer.SerializeToElement(param, JsonContext.Default.Options);
        return msg;
    }

    /// <summary>序列化为JSON字节</summary>
    public byte[] Serialize() =>
        JsonSerializer.SerializeToUtf8Bytes(this, JsonContext.Default.Options);
}

#endregion

#region 状态数据模型

/// <summary>学生端完整状态快照</summary>
public class StudentStatus
{
    [JsonPropertyName("machine_name")]
    public string MachineName { get; set; } = Environment.MachineName;

    [JsonPropertyName("ip_address")]
    public string IpAddress { get; set; } = string.Empty;

    [JsonPropertyName("volume")]
    public float Volume { get; set; }

    [JsonPropertyName("muted")]
    public bool Muted { get; set; }

    [JsonPropertyName("app_control_mode")]
    public string AppControlMode { get; set; } = "blacklist"; // "blacklist" | "whitelist"

    [JsonPropertyName("running_processes")]
    public string[] RunningProcesses { get; set; } = [];

    [JsonPropertyName("network_blocked")]
    public bool NetworkBlocked { get; set; }

    [JsonPropertyName("website_filter_enabled")]
    public bool WebsiteFilterEnabled { get; set; }

    [JsonPropertyName("online")]
    public bool Online { get; set; } = true;

    [JsonPropertyName("last_heartbeat")]
    public string LastHeartbeat { get; set; } = DateTime.UtcNow.ToString("o");

    [JsonPropertyName("os_version")]
    public string OsVersion { get; set; } = Environment.OSVersion.VersionString;
}

/// <summary>风险告警数据</summary>
public class RiskAlert
{
    [JsonPropertyName("machine_name")]
    public string MachineName { get; set; } = string.Empty;

    [JsonPropertyName("ip_address")]
    public string IpAddress { get; set; } = string.Empty;

    [JsonPropertyName("behavior")]
    public string Behavior { get; set; } = string.Empty;

    [JsonPropertyName("behavior_type")]
    public string BehaviorType { get; set; } = "unknown"; // process_launch | service_attack | network_change | system_tool | other

    [JsonPropertyName("detail")]
    public string Detail { get; set; } = string.Empty;

    [JsonPropertyName("severity")]
    public string Severity { get; set; } = "info"; // info | warning | critical

    [JsonPropertyName("timestamp")]
    public string Timestamp { get; set; } = DateTime.UtcNow.ToString("o");

    [JsonPropertyName("screenshot_data")]
    public string? ScreenshotBase64 { get; set; } // 可选截屏
}

/// <summary>注册请求（学生端→教师端）</summary>
public class RegisterRequest
{
    [JsonPropertyName("machine_name")]
    public string MachineName { get; set; } = Environment.MachineName;

    [JsonPropertyName("ip_address")]
    public string IpAddress { get; set; } = string.Empty;

    [JsonPropertyName("os_version")]
    public string OsVersion { get; set; } = Environment.OSVersion.VersionString;

    [JsonPropertyName("student_id")]
    public string? StudentId { get; set; }

    [JsonPropertyName("group")]
    public string Group { get; set; } = "default";
}

/// <summary>注册确认（教师端→学生端）</summary>
public class RegisterAck
{
    [JsonPropertyName("accepted")]
    public bool Accepted { get; set; } = true;

    [JsonPropertyName("assigned_group")]
    public string AssignedGroup { get; set; } = "default";

    [JsonPropertyName("server_time")]
    public string ServerTime { get; set; } = DateTime.UtcNow.ToString("o");
}

/// <summary>音量控制参数</summary>
public class VolumeParams
{
    [JsonPropertyName("level")]
    public float Level { get; set; }

    [JsonPropertyName("max_level")]
    public float MaxLevel { get; set; } = 1.0f;
}

/// <summary>静音控制参数</summary>
public class MuteParams
{
    [JsonPropertyName("mute")]
    public bool Mute { get; set; }
}

/// <summary>程序管控模式切换</summary>
public class AppControlModeParams
{
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "blacklist"; // "blacklist" | "whitelist"
}

/// <summary>程序名单更新</summary>
public class AppListParams
{
    [JsonPropertyName("entries")]
    public string[] Entries { get; set; } = [];
}

/// <summary>网络白名单更新</summary>
public class NetworkWhitelistParams
{
    [JsonPropertyName("ip_ranges")]
    public string[] IpRanges { get; set; } = [];

    [JsonPropertyName("domains")]
    public string[] Domains { get; set; } = [];
}

/// <summary>网站过滤参数</summary>
public class WebsiteFilterParams
{
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "blacklist"; // "blacklist" | "whitelist"

    [JsonPropertyName("urls")]
    public string[] Urls { get; set; } = [];
}

/// <summary>自定义命令参数</summary>
public class CustomCommandParams
{
    [JsonPropertyName("command")]
    public string Command { get; set; } = string.Empty;

    [JsonPropertyName("args")]
    public string? Args { get; set; }

    [JsonPropertyName("timeout_sec")]
    public int TimeoutSec { get; set; } = 30;
}

#endregion

#region JSON 序列化配置

/// <summary>全局 JSON 序列化上下文（源生成器，高性能）</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(JfMessage))]
[JsonSerializable(typeof(StudentStatus))]
[JsonSerializable(typeof(RiskAlert))]
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(RegisterAck))]
[JsonSerializable(typeof(VolumeParams))]
[JsonSerializable(typeof(MuteParams))]
[JsonSerializable(typeof(AppControlModeParams))]
[JsonSerializable(typeof(AppListParams))]
[JsonSerializable(typeof(NetworkWhitelistParams))]
[JsonSerializable(typeof(WebsiteFilterParams))]
[JsonSerializable(typeof(CustomCommandParams))]
public partial class JsonContext : JsonSerializerContext
{
}

#endregion
