# JFstgrab

> 机房智能管理系统 — 学生端管控 + 教师端控制面板  
> Classroom management system — student agent + teacher console

[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](https://www.gnu.org/licenses/gpl-3.0)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-purple)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Electron 28](https://img.shields.io/badge/Electron-28-blueviolet)](https://www.electronjs.org/)
[![React 18](https://img.shields.io/badge/React-18-61dafb)](https://react.dev)
[![Platform](https://img.shields.io/badge/Platform-Windows-0078d4)](https://www.microsoft.com/windows)

---

**EN:** Teacher controls all student machines in a computer lab. Student agent runs as a Windows service — can't be killed or bypassed by students.

**CN:** 教师端一键控制机房所有学生机。学生端以 Windows 服务方式后台运行，学生无法绕过或关闭。

---

## Quick Start / 快速开始

<details open>
<summary><b>🇨🇳 中文</b></summary>

```powershell
# 学生端 — 下载即用，Demo 模式测试所有功能
cd student-client
dotnet publish JFstgrab.Service -c Release -o publish/service --self-contained -r win-x64
.\publish\service\JFstgrab.Service.exe --demo

# 教师端 — 装依赖启动
cd teacher-client
$env:ELECTRON_MIRROR="https://npmmirror.com/mirrors/electron/"
npm install
npm run dev
```

更多: [怎么开发/编译](docs/dev-guide.md) · [怎么部署](docs/deployment-guide.md)
</details>

<details>
<summary><b>🇬🇧 English</b></summary>

```powershell
# Student agent — standalone demo mode
cd student-client
dotnet publish JFstgrab.Service -c Release -o publish/service --self-contained -r win-x64
.\publish\service\JFstgrab.Service.exe --demo

# Teacher console
cd teacher-client
npm install
npm run dev
```
</details>

---

## Features / 功能

| Category | Student Agent | Teacher Console |
|----------|---------------|-----------------|
| Network / 通信 | WebSocket client, heartbeat, auto-reconnect | WS server :9452 |
| Volume / 音量 | Core Audio API + 500ms guard loop | slider, mute, max limit |
| Process / 程序 | WMI blacklist/whitelist, polling fallback | edit & push lists |
| Network / 网络 | `netsh` firewall block/allow rule | one-click block/restore |
| Website / 网站 | hosts DNS redirect | domain list (black/whitelist) |
| Monitoring / 监测 | detect taskmgr/cmd/regedit, report alerts | rolling alert panel |
| Remote / 远程 | lock/restart/shutdown | one-click commands |
| Logging / 日志 | local SQLite | JSON file storage |
| Protection / 保护 | SYSTEM service, registry ACL, password gate | — |

---

## Repo Structure / 目录结构

```
JFstgrab/
├── student-client/        # C# .NET 8 — student agent
│   ├── JFstgrab.Common/   # protocol models, JSON serializer
│   ├── JFstgrab.Service/  # Windows service + demo mode
│   ├── JFstgrab.Tray/     # system tray icon
│   ├── JFstgrab.Driver/   # kernel driver framework (reference)
│   ├── deploy.ps1         # one-click deployment script
│   └── deploy.bat         # double-click deploy
├── teacher-client/         # Electron + React + Ant Design
│   ├── src/main/          # Electron main process (WS server, storage)
│   └── src/renderer/      # React frontend
├── deployment/             # batch deployment scripts
│   ├── Autounattend.xml    # Windows unattended answer file
│   ├── hardening.ps1      # system lockdown script
│   └── sysprep.ps1        # image capture/deploy
└── docs/                   # documentation
    ├── [English Index](docs/README.md)
    ├── [系统架构](docs/architecture.md)
    ├── [通信协议](docs/protocol-spec.md)
    ├── [学生端模块](docs/student-client-api.md)
    ├── [教师端操作](docs/teacher-client-guide.md)
    ├── [开发/编译](docs/dev-guide.md)
    ├── [部署指南](docs/deployment-guide.md)
    └── [维护手册](docs/maintenance.md)
```

---

## Tech Stack / 技术栈

| Component | Technology |
|-----------|-----------|
| Student agent | C#, .NET 8, NAudio, WPF, WinForms, System.Management, Microsoft.Data.Sqlite |
| Teacher console | Electron 28, React 18, TypeScript, Ant Design 5, ws (WebSocket) |
| Deployment | Autounattend.xml, PowerShell, sysprep, DISM, WinPE |

---

## License / 许可证

[GNU General Public License v3.0](LICENSE) — 2026 mierstan

---

<p align="center">
  <a href="https://github.com/mierstan/JFstgrab">GitHub</a>
  · <a href="docs/README.md">Documentation</a>
  · <a href="docs/dev-guide.md">Build</a>
  · <a href="docs/deployment-guide.md">Deploy</a>
</p>
