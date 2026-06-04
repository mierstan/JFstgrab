# 学生端各模块说明

## 文件结构

```
JFstgrab.Service/
├── Program.cs            入口，支持 --demo/--console/--install/--uninstall
├── JFstgrabService.cs    主控，收指令 → 分发给各模块
├── WebSocketClient.cs    连教师端、心跳、自动重连
├── VolumeController.cs   音量（NAudio Core Audio）
├── ProcessGuard.cs       进程拦截（WMI + 轮询）
├── NetworkController.cs  网络控制（netsh）
├── WebsiteFilter.cs      网站过滤（hosts）
├── RiskMonitor.cs        风险检测 + 告警
├── LogDatabase.cs        SQLite 日志
├── DemoMode.cs           Demo 本地直调
├── NativeMethods.cs      LockWorkStation 等 Win32 API
└── ServiceInstaller.cs   安装/卸载 Windows 服务
```

## 怎么跑

```
--demo      本地直调模式，交互菜单测功能
--console   控制台跑，自己连教师端
--install   装服务（管理员）
--uninstall 卸服务（管理员）
无参数      SCM 托管启动（服务模式）
```

Demo 模式不用连教师端，菜单直接调底层模块。

地址配在 `HKLM\SOFTWARE\JFstgrab\Config`。改 `ServerAddress` 和 `ServerPort`。

## 各模块怎么工作

### VolumeController

用 NAudio 拿 `IAudioEndpointVolume`，操作系统主音量。

```csharp
var vc = new VolumeController();
vc.SetVolume(0.35f);        // 设 35%
vc.SetMute(true);           // 静音
vc.StartGuard();            // 开守护（每 500ms 拉回）
```

守护开了之后，设好目标值就完事。后台线程每 500ms 对比实际值和目标值，偏了就拉回。停止守护用 `StopGuard()`。

### ProcessGuard

两种模式：

- 黑名单：名单里有的才杀
- 白名单：名单里没有的一律杀（严格模式）

实现：

1. WMI 监听 `Win32_ProcessStartTrace` 事件，进程创建时判断
2. WMI 拿不到权限就退化成一秒一次的轮询

系统进程永远不杀：smss.exe、csrss.exe、services.exe、lsass.exe、svchost.exe、explorer.exe 这些。

白名单模式也留了后路：explorer.exe、dwm.exe、winlogon.exe、JFstgrab 自己、conhost.exe 始终放行。

黑名单/白名单列表存在注册表 `HKLM\SOFTWARE\JFstgrab\Policies`。

### NetworkController

用 netsh 加防火墙出站阻止规则。规则名都带 `JFstgrab_Net_` 前缀，恢复的时候精确删。

白名单模式是加允许规则 + 改 hosts 文件。

**需要管理员权限。** 服务模式跑在 SYSTEM 下自带。

### WebsiteFilter

改 `%windir%\System32\drivers\etc\hosts` 文件。

加了标记行（`#JFstgrabWeb`），清理的时候按标记删。不会影响 hosts 里其他人写的东西。

首次应用会备份 hosts 文件，方便恢复。

### RiskMonitor

监听 WMI 进程事件，检测敏感进程：

- taskmgr.exe、regedit.exe、cmd.exe、powershell.exe — 这些是系统工具
- sc.exe、net.exe、taskkill.exe — 这些可能攻击 JFstgrab 自己

检测到就触发 `OnRiskDetected` 事件，告警推到教师端同时写本地日志。

### LogDatabase

SQLite 数据库，位置 `%ProgramData%\JFstgrab\jfstgrab_log.db`。

三个表：events（通用日志）、risk_alerts（告警）、commands（收到的指令）。

### WebSocketClient

连教师端 `ws://{host}:9452/student`。断线自动重连。心跳 5 秒一次。

连接成功先发 register，然后开两个并行任务：接收循环 + 心跳循环。

## 托盘

`JFstgrab.Tray.exe` 是任务栏图标。悬停能看到状态。右键有个"调试选项"，输密码 586653 进调试窗口。

调试窗口能：
- 查看 SQLite 日志
- ipconfig 网络诊断
- 刷新 DNS
- 重置防火墙
- 临时停服务
- 完全卸载

## 内核驱动（框架代码）

`JFstgrab.Driver/DriverEntry.c` 是 `PsSetCreateProcessNotifyRoutine` 的内核实现。进程创建在内核层拦住，用户态代码完全来不及跑。

编译要 WDK，部署要 EV 代码签名。当前是框架代码，供后续加固用。

---
[⬅ 返回文档首页](README.md) · [通信协议](protocol-spec.md) · [系统架构](architecture.md) · [教师端操作](teacher-client-guide.md) · [GitHub](https://github.com/mierstan/JFstgrab)
