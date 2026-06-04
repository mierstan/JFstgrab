# 系统是怎么搭的

## 整体

```
教师端 (Electron + React)
  │  WebSocket :9452
  ├── 学生机 #1 (Windows 服务)
  ├── 学生机 #2
  └── 学生机 #N
```

- 教师端起一个 WebSocket 服务，学生端连过来
- 心跳 5 秒一次，15 秒没收到就离线
- 掉线自动重连，1s→2s→4s→...→60s
- JSON 明文，目前没用 TLS

## 学生端

```
托盘图标 (JFstgrab.Tray)
    │
JFstgrabService (Windows 服务，SYSTEM 权限)
    ├── WebSocketClient     — 连教师端
    ├── VolumeController    — NAudio 操作系统音量
    ├── ProcessGuard        — WMI 监听进程创建，拦截黑名单
    ├── NetworkController   — netsh 操作防火墙
    ├── WebsiteFilter       — 改 hosts 文件
    ├── RiskMonitor         — 检测敏感进程，上报告警
    └── LogDatabase         — 本地 SQLite 记日志
```

C# .NET 8，NuGet 依赖：NAudio、Microsoft.Data.Sqlite、System.Management。

音量用了 NAudio 的 Core Audio API 封装，不用手写 COM interop。有守护线程每 500ms 检查一次，学生拖回去也白搭。

进程拦截优先用 WMI Win32_ProcessStartTrace 事件，拿不到 WMI 权限的时候降级成轮询（1 秒扫一次）。

网络操作用 netsh advfirewall 加出站阻止规则，断网后记录规则名，恢复的时候精确删除。

网站过滤改 hosts 文件，标记过的行后面好清理。黑名单模式加 127.0.0.1 指向，白名单模式不做重定向。

托盘图标右键有隐藏的调试菜单，密码 586653。进去能看日志、重置网络、临时退出、卸载。

## 教师端

```
Electron 主进程
├── WebSocket Server (ws 库，9452 端口)
├── 数据存储 (JSON 文件)
└── IPC 桥接

React 前端 (Ant Design)
├── StudentTable     — 学生列表
├── ControlPanel     — 控制面板
└── AlertPanel       — 告警面板
```

数据存在 `%APPDATA%\jfstgrab-teacher\jfstgrab_teacher_data.json`，就是一个 JSON 文件。想换 SQLite 的话把 database.ts 里的实现换了就行。

前端用 Vite 打包，开发时热更新。Electron 窗口在开发模式从 localhost:5173 加载，生产模式读打包后的文件。

## 目前搞定的和还没搞的

已经能用的：

- WebSocket 通信、心跳、重连
- NAudio 音量控制 + 守护拉回
- 进程黑/白名单（WMI 监听 + 轮询降级）
- netsh 断网/恢复
- hosts 网站过滤
- 敏感进程监测告警
- 锁屏/重启/关机
- 托盘 + 密码调试界面
- Demo 本地直调模式
- 教师端 UI + WS 服务端
- 批量部署脚本

还没搞的：

- 内核驱动（框架代码写好了，编译需要 WDK + EV 签名）
- 教师端统计图表
- 截屏功能
- TLS 加密通信
- WFP 网络层过滤替代 netsh

## 保护机制

学生端跑在 SYSTEM 权限下，注册成 Windows 服务，失败自动重启。

注册表 `HKLM\SOFTWARE\JFstgrab` 加了 ACL，普通用户写不了。

托盘只有一个调试入口，要输密码 586653 才能进。里面能临时停服务或卸载。

教师端可以远程发 uninstall 指令卸载学生端。真到了物理恢复的时候，拿 WinPE U 盘启动删文件就行。

---
[⬅ 返回文档首页](README.md) · [通信协议](protocol-spec.md) · [学生端模块](student-client-api.md) · [教师端操作](teacher-client-guide.md) · [GitHub](https://github.com/mierstan/JFstgrab)
