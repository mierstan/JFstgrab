# 怎么跑起来

## 学生端

### 需要什么

- .NET 8 SDK
- Windows 10/11
- 管理员权限（装服务、操作防火墙需要）

### 编译

```powershell
cd student-client
dotnet build -c Release

# 自包含发布（不依赖 .NET 运行时，文件大一点）
dotnet publish JFstgrab.Service -c Release -o publish/service --self-contained -r win-x64
dotnet publish JFstgrab.Tray -c Release -o publish/tray --self-contained -r win-x64
```

发布后 `publish/service/` 目录大概 74MB，`publish/tray/` 大概 162MB。

### 运行

```powershell
# Demo 演示 — 不用连教师端，直接菜单测所有功能
.\publish\service\JFstgrab.Service.exe --demo

# 控制台调试 — 手动连教师端
.\publish\service\JFstgrab.Service.exe --console

# 装成 Windows 服务（开机自启）
.\publish\service\JFstgrab.Service.exe --install

# 卸载服务
.\publish\service\JFstgrab.Service.exe --uninstall
```

### 配置教师端地址

注册表 `HKLM\SOFTWARE\JFstgrab\Config` 里改 `ServerAddress` 和 `ServerPort`，默认连 `127.0.0.1:9452`。

---

## 教师端

### 需要什么

- Node.js 18+
- Windows 10/11

### 安装依赖

```powershell
cd teacher-client

# 国内先设镜像，不然 Electron 下不动
$env:ELECTRON_MIRROR="https://npmmirror.com/mirrors/electron/"

npm install
```

### 跑起来

```powershell
npm run dev
```

这个命令会同时干三件事：
1. 编译 TypeScript 主进程代码
2. 起 Vite 开发服务器 (localhost:5173)
3. 打开 Electron 窗口

窗口出来就说明跑起来了，日志里应该看到：
```
[DB] 数据存储初始化完成: ...
[WS] JFstgrab 教师端服务器启动在端口 9452
```

教师端需要放行 9452 端口让局域网学生机能连进来：
```powershell
New-NetFirewallRule -DisplayName "JFstgrab Teacher" -Direction Inbound -Protocol TCP -LocalPort 9452 -Action Allow
```

### 打包

```powershell
npm run build
npm run pack
# 安装程序在 release/ 目录
```

---

## 依赖关系

```
JFstgrab.Common          ← Common 项目被 Service 和 Tray 共同引用
    ↑
    ├── JFstgrab.Service  ← NuGet: Microsoft.Data.Sqlite, NAudio, System.Management
    └── JFstgrab.Tray     ← NuGet: Microsoft.Data.Sqlite, WPF + WinForms
```

```
teacher-client/
├── 主进程 (src/main)     ← ws, electron, electron-store
└── 前端 (src/renderer)   ← react, antd, dayjs
数据存 JSON 文件，不依赖数据库
```

---

## 跑 Demo 菜单说明

```
1. 设置音量       2. 静音切换
3. 切换黑/白名单  4. 更新黑名单     5. 更新白名单
6. 一键断网       7. 恢复网络       8. 下发网站过滤
9. 锁屏
r. 请求状态上报   s. 显示进程
custom. 自定义命令
q. 退出 Demo      ? / help. 显示菜单
```

音量有守护，你设成 30%，手动拖到 100%，半秒内自动拉回。断网需要管理员权限。

---

### 相关文档

- [通信协议](protocol-spec.md) — JSON 指令定义
- [教师端操作](teacher-client-guide.md) — 界面用法
- [部署指南](deployment-guide.md) — 批量部署
- [维护手册](maintenance.md) — 改配置/加功能

---

## 常见编译报错

**CS0234: System.Management 不存在**

`JFstgrab.Service.csproj` 里加：
```xml
<PackageReference Include="System.Management" Version="8.*" />
```

**CS1069: ServiceBase 找不到**

加：
```xml
<PackageReference Include="System.ServiceProcess.ServiceController" Version="8.*" />
```

**CS0104: Application 不明确的引用**

WPF 和 WinForms 类型冲突。在 TrayApp.csproj 里 `ImplicitUsings` 设成 `disable`，WinForms 类用 `WinForms.xxx` 引用。

**匿名类型序列化报错**

源码生成器不支持匿名类型，用 `JsonSerializer.SerializeToElement(obj)` 不带 `JsonContext.Default.Options`。

---

## 测试清单

### 学生端

- [ ] 音量设了能不能拖回来（守护）
- [ ] 黑名单程序启动后是否被杀
- [ ] 断网后浏览器能不能打开网页
- [ ] hosts 文件有没有加上过滤规则
- [ ] 打开任务管理器有没有报告警
- [ ] 锁屏是否立即生效
- [ ] 托盘密码 586653 能不能进调试界面

### 教师端

- [ ] 9452 端口是否在监听
- [ ] 学生端上线是否出现在列表
- [ ] 指令能不能发过去
- [ ] 告警能不能实时显示
- [ ] 退出再开数据还在不在

---
[⬅ 返回文档首页](README.md) · [协议规范](protocol-spec.md) · [学生端模块](student-client-api.md) · [教师端操作](teacher-client-guide.md) · [GitHub](https://github.com/mierstan/JFstgrab)
