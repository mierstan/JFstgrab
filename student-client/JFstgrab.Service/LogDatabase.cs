using Microsoft.Data.Sqlite;

namespace JFstgrab.Service;

/// <summary>
/// 本地 SQLite 日志数据库 — 持久化所有操作事件和告警记录
/// 数据库文件路径: %ProgramData%\JFstgrab\jfstgrab_log.db
/// </summary>
public class LogDatabase : IDisposable
{
    private SqliteConnection? _connection;
    private readonly string _dbPath;
    private readonly object _lock = new();
    private bool _disposed;

    public LogDatabase()
    {
        var dir = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.CommonApplicationData), "JFstgrab");
        Directory.CreateDirectory(dir);
        _dbPath = Path.Combine(dir, "jfstgrab_log.db");
    }

    /// <summary>初始化数据库表结构</summary>
    public void Initialize()
    {
        lock (_lock)
        {
            _connection?.Close();
            _connection?.Dispose();

            _connection = new SqliteConnection($"Data Source={_dbPath}");
            _connection.Open();

            // 事件日志表
            using var cmd1 = _connection.CreateCommand();
            cmd1.CommandText = @"
                CREATE TABLE IF NOT EXISTS events (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    timestamp TEXT NOT NULL,
                    category TEXT NOT NULL,   -- service, connection, command, risk, error
                    level TEXT NOT NULL,       -- info, warn, error, critical
                    message TEXT NOT NULL,
                    detail TEXT
                );
                CREATE INDEX IF NOT EXISTS idx_events_ts ON events(timestamp);
                CREATE INDEX IF NOT EXISTS idx_events_cat ON events(category);
            ";
            cmd1.ExecuteNonQuery();

            // 风险告警表
            using var cmd2 = _connection.CreateCommand();
            cmd2.CommandText = @"
                CREATE TABLE IF NOT EXISTS risk_alerts (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    timestamp TEXT NOT NULL,
                    machine_name TEXT NOT NULL,
                    ip_address TEXT,
                    behavior TEXT NOT NULL,
                    behavior_type TEXT NOT NULL,
                    detail TEXT,
                    severity TEXT NOT NULL,
                    screenshot BLOB
                );
                CREATE INDEX IF NOT EXISTS idx_alerts_ts ON risk_alerts(timestamp);
            ";
            cmd2.ExecuteNonQuery();

            // 指令记录表
            using var cmd3 = _connection.CreateCommand();
            cmd3.CommandText = @"
                CREATE TABLE IF NOT EXISTS commands (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    timestamp TEXT NOT NULL,
                    command_type TEXT NOT NULL,
                    source TEXT,
                    params TEXT,
                    result TEXT,
                    status TEXT NOT NULL
                );
            ";
            cmd3.ExecuteNonQuery();
        }
    }

    /// <summary>记录一条日志（同步写入 SQLite，非阻塞调用）</summary>
    public Task LogAsync(string category, string level, string message, string? detail = null)
    {
        lock (_lock)
        {
            try
            {
                if (_connection == null) return Task.CompletedTask;

                using var cmd = _connection.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO events (timestamp, category, level, message, detail)
                    VALUES ($ts, $cat, $lvl, $msg, $detail)";
                cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("o"));
                cmd.Parameters.AddWithValue("$cat", category);
                cmd.Parameters.AddWithValue("$lvl", level);
                cmd.Parameters.AddWithValue("$msg", message);
                cmd.Parameters.AddWithValue("$detail", detail as object ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
            catch { /* 日志记录失败不应影响主要功能 */ }
        }
        return Task.CompletedTask;
    }

    /// <summary>记录风险告警（同步写入 SQLite）</summary>
    public Task LogRiskAlertAsync(Common.RiskAlert alert)
    {
        lock (_lock)
        {
            try
            {
                if (_connection == null) return Task.CompletedTask;

                using var cmd = _connection.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO risk_alerts (timestamp, machine_name, ip_address, behavior, behavior_type, detail, severity)
                    VALUES ($ts, $name, $ip, $behavior, $type, $detail, $severity)";
                cmd.Parameters.AddWithValue("$ts", alert.Timestamp);
                cmd.Parameters.AddWithValue("$name", alert.MachineName);
                cmd.Parameters.AddWithValue("$ip", alert.IpAddress);
                cmd.Parameters.AddWithValue("$behavior", alert.Behavior);
                cmd.Parameters.AddWithValue("$type", alert.BehaviorType);
                cmd.Parameters.AddWithValue("$detail", alert.Detail);
                cmd.Parameters.AddWithValue("$severity", alert.Severity);
                cmd.ExecuteNonQuery();
            }
            catch { /* 日志记录失败不应影响主要功能 */ }
        }
        return Task.CompletedTask;
    }

    /// <summary>查询最近的日志（供调试界面使用）</summary>
    public List<Dictionary<string, object?>> QueryRecent(int limit = 100)
    {
        lock (_lock)
        {
            var results = new List<Dictionary<string, object?>>();
            try
            {
                if (_connection == null) return results;

                using var cmd = _connection.CreateCommand();
                cmd.CommandText = $"SELECT * FROM events ORDER BY id DESC LIMIT {limit}";
                using var reader = cmd.ExecuteReader();

                while (reader.Read())
                {
                    var row = new Dictionary<string, object?>();
                    for (int i = 0; i < reader.FieldCount; i++)
                        row[reader.GetName(i)] = reader.GetValue(i);
                    results.Add(row);
                }
            }
            catch { }
            return results;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_lock)
        {
            _connection?.Close();
            _connection?.Dispose();
            _connection = null;
        }
    }
}
