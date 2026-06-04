# JSON 通信协议

教师端和学生端用 WebSocket 通信，文本帧，JSON 格式。教师端是服务端，端口 9452。

## 消息格式

每条消息长这样：

```json
{
  "type": "指令",
  "id": "a1b2c3d4e5f6",
  "timestamp": "2026-05-25T08:30:00.000Z",
  "source": "PC-STU-001",
  "target": ["all"],
  "params": { }
}
```

- `type` — 干什么
- `id` — 消息 ID，12 位 hex
- `target` — 发给谁。`["all"]` 是所有人，`["PC-STU-001"]` 是某台机器，`["group1"]` 是某一组
- `params` — 参数，看指令类型

## 学生端发过来的

### register — 上线报到

```json
{
  "type": "register",
  "source": "PC-STU-001",
  "params": {
    "machine_name": "PC-STU-001",
    "ip_address": "192.168.1.101",
    "os_version": "Microsoft Windows NT 10.0.19045.0",
    "group": "default"
  }
}
```

### heartbeat — 心跳

每 5 秒一次。教师端 15 秒没收到就标离线。

```json
{ "type": "heartbeat", "source": "PC-STU-001" }
```

### status_report — 状态上报

```json
{
  "type": "status_report",
  "source": "PC-STU-001",
  "params": {
    "volume": 0.35,
    "muted": false,
    "app_control_mode": "blacklist",
    "running_processes": ["explorer.exe", "chrome.exe"],
    "network_blocked": false
  }
}
```

### risk_alert — 风险告警

```json
{
  "type": "risk_alert",
  "source": "PC-STU-001",
  "params": {
    "machine_name": "PC-STU-001",
    "behavior": "系统工具启动: taskmgr.exe",
    "behavior_type": "system_tool",
    "detail": "打开了任务管理器",
    "severity": "warning"
  }
}
```

severity 取值：`info`、`warning`、`critical`

behavior_type 取值：`process_launch`、`service_attack`、`network_change`、`system_tool`、`other`

### ack — 执行回执

```json
{
  "type": "ack",
  "id": "刚才收到的指令ID",
  "params": { "status": "ok", "message": "音量已设置: 35%" }
}
```

## 教师端发过去的

### register_ack — 确认上线

```json
{
  "type": "register_ack",
  "target": ["PC-STU-001"],
  "params": { "accepted": true, "assigned_group": "default" }
}
```

### set_volume — 设音量

```json
{
  "type": "set_volume",
  "target": ["all"],
  "params": { "level": 0.35, "max_level": 0.80 }
}
```

level 和 max_level 都是 0.0 到 1.0。

### mute — 静音

```json
{
  "type": "mute",
  "target": ["all"],
  "params": { "mute": true }
}
```

### set_app_control_mode — 切名单模式

```json
{
  "type": "set_app_control_mode",
  "target": ["all"],
  "params": { "mode": "whitelist" }
}
```

mode 取值 `blacklist` 或 `whitelist`。

### update_app_blacklist — 更新黑名单

```json
{
  "type": "update_app_blacklist",
  "params": { "entries": ["notepad.exe", "calc.exe"] }
}
```

### update_app_whitelist — 更新白名单

格式同上。

### block_network — 断网

```json
{ "type": "block_network" }
```

### restore_network — 恢复网络

```json
{ "type": "restore_network" }
```

### update_website_filter — 网站过滤

```json
{
  "type": "update_website_filter",
  "params": { "mode": "blacklist", "urls": ["game.com", "video.com"] }
}
```

### lock_screen / restart / shutdown

```json
{ "type": "lock_screen", "target": ["PC-STU-001"] }
{ "type": "restart", "target": ["group1"] }
{ "type": "shutdown", "target": ["PC-STU-001"] }
```

### uninstall — 远程卸载

```json
{ "type": "uninstall", "target": ["PC-STU-001"] }
```

谨慎用，会停服务、删规则、删自身。

### custom_command — 跑命令

```json
{
  "type": "custom_command",
  "target": ["PC-STU-001"],
  "params": { "command": "cmd.exe", "args": "/c dir", "timeout_sec": 30 }
}
```

### request_status — 要状态

```json
{ "type": "request_status", "target": ["all"] }
```

学生端收到后回一个 status_report。

## 通信规则

- 心跳间隔 5 秒，超时 15 秒
- 掉线重连：1s → 2s → 4s → 8s ... 最多 60s，连上后重置
- target 为空或者 `["all"]`/`["broadcast"]` 就是广播
- 可以设某个机器名或者分组名
- 一条消息可以发多个 target

---

[⬅ 返回文档首页](README.md) · [学生端模块](student-client-api.md) · [教师端操作](teacher-client-guide.md) · [开发指南](dev-guide.md) · [GitHub](https://github.com/mierstan/JFstgrab)
