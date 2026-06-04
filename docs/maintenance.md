# 维护手册 — 改哪、在哪改

## 改教师端地址/端口

三种方式，优先级从高到低：

**1. 用命令行（最方便）**

```powershell
# 看当前配置
.\JFstgrab.Service.exe --status

# 改地址（自动写 config.json + 注册表）
.\JFstgrab.Service.exe --config 192.168.1.100
.\JFstgrab.Service.exe --config 192.168.1.100 9452
```

**2. 改 config.json**

程序同目录下 `config.json`：
```json
{"teacher_address": "192.168.1.100", "teacher_port": 9452}
```

启动时自动读取，优先级最高。

**3. 改代码**

文件：`JFstgrab.Service/JFstgrabService.cs` 第 14-15 行

```csharp
public static string ServerAddress { get; set; } = "127.0.0.1";
public static int ServerPort { get; set; } = 9452;
```

改了重新编译。一般不这么干。

## 一键部署学生端

```powershell
# 方式一：命令行
.\JFstgrab.Service.exe --deploy 192.168.1.100

# 方式二：PowerShell 脚本
.\deploy.ps1 -TeacherIp 192.168.1.100

# 方式三：双击 bat（默认连 192.168.1.100，改 bat 里的 TEACHER_IP）
双击 deploy.bat
```

干了什么：写 config.json → 写注册表 → 停旧服务 → 装服务 → 启动。需要管理员权限。

**教师端端口**

文件：`teacher-client/src/main/main.ts` 第 19 行

```typescript
const WS_PORT = 9452;
```

防火墙也要跟着改。

---

## 改调试密码

文件：`JFstgrab.Tray/TrayApp.cs` 第 37 行

```csharp
private const string DebugPassword = "586653";
```

改了这行，托盘右键输的密码就变了。

---

## 加一条教师端指令

三处要改：

**1. 协议定义**

`JFstgrab.Common/Protocol.cs` — `TeacherCommands` 类里加常量：

```csharp
public const string YourCommand = "your_command";
```

同文件下面加参数类（如果需要）：

```csharp
public class YourCommandParams
{
    [JsonPropertyName("your_field")]
    public string YourField { get; set; } = "";
}
```

然后在 `JsonContext` 上加 `[JsonSerializable(typeof(YourCommandParams))]`。

**2. 学生端处理逻辑**

`JFstgrab.Service/JFstgrabService.cs` — `OnMessageReceived` 方法的 switch 里加 case：

```csharp
case TeacherCommands.YourCommand:
    HandleYourCommand(msg);
    break;
```

然后加处理方法：

```csharp
private void HandleYourCommand(JfMessage msg)
{
    var p = msg.GetParams<YourCommandParams>();
    if (p == null) return;
    // 干你的事
    _ = SendAck(msg.Id, "ok", "搞定了");
}
```

**3. 教师端发送入口**

`teacher-client/src/renderer/components/ControlPanel.tsx` — 加按钮：

```tsx
<Button onClick={() => cmd('your_command', { your_field: 'value' })}>
  你的按钮
</Button>
```

如果要在学生端 Demo 菜单里测，改 `JFstgrab.Service/DemoMode.cs` 的 switch。

---

## 加一个新的学生端模块

比如要加一个 U 盘管控模块：

1. `JFstgrab.Service/` 下新建 `USBGuard.cs`
2. 在 `JFstgrabService.cs` 的构造函数里 `new USBGuard()`
3. `StartAsync` 里调 `_usbGuard.Start()`
4. `StopAsync` 里调 `_usbGuard.Stop()`
5. 按上面的流程加指令

---

## 改教师端 UI

所有前端代码在 `teacher-client/src/renderer/`：

| 文件 | 内容 |
|------|------|
| `App.tsx` | 整体布局、顶部栏 |
| `components/StudentTable.tsx` | 学生列表表格 |
| `components/ControlPanel.tsx` | 左侧控制面板 |
| `components/AlertPanel.tsx` | 底部告警滚动区 |
| `styles/global.css` | 全局样式 |

Ant Design 组件直接用 `<Button>`、`<Table>`、`<Slider>` 这些，改起来和普通 React 项目一样。

---

## 改教师端数据存储

`teacher-client/src/main/database.ts`

当前是 JSON 文件存储。想换 SQLite 的话，之前有 `better-sqlite3` 版本的实现可以参考（commit 历史里找或者照着 sql.js 版本的声明文件结构改）。

`getAlerts`、`getLogs`、`logCommand`、`logAlert` 这几个方法的签名别变，其他地方不感知底层实现。

---

## 改协议格式

如果要在消息里加字段，改两处：

1. `JFstgrab.Common/Protocol.cs` — `JfMessage` 类加属性
2. 教师端的 `teacher-client/src/main/websocket-server.ts` — 消息构造和解析

两边 JSON 字段名要对上。`Protocol.cs` 里 `JsonPropertyName` 属性声明的是线路上用的字段名。

---

## 改 Demo 菜单

`JFstgrab.Service/DemoMode.cs`

- `PrintMenu()` — 菜单文字
- `RunConsoleMenu()` 的 switch — 命令分发
- 每个 `Cmd_xxx()` 方法 — 具体操作

Demo 是本地直接调 VolumeController / ProcessGuard 这些，不经过 WebSocket。

---

## 关键文件速查

```
改协议 ──→ JFstgrab.Common/Protocol.cs
改学生端逻辑 ──→ JFstgrab.Service/JFstgrabService.cs
改学生端子模块 ──→ JFstgrab.Service/[模块名].cs
改通信 ──→ JFstgrab.Service/WebSocketClient.cs        (学生端)
            teacher-client/src/main/websocket-server.ts (教师端)
改托盘 ──→ JFstgrab.Tray/TrayApp.cs
改密码 ──→ JFstgrab.Tray/TrayApp.cs 第37行
改教师端UI ──→ teacher-client/src/renderer/components/
改教师端数据 ──→ teacher-client/src/main/database.ts
改部署 ──→ deployment/hardening.ps1
改安装选项 ──→ deployment/Autounattend.xml
改文档 ──→ docs/
学生端部署 ──→ student-client/deploy.ps1
               student-client/deploy.bat
配教师端IP ──→ config.json (程序同目录)
               注册表 HKLM\SOFTWARE\JFstgrab\Config
```

## 常用命令

```powershell
# ===== 学生端 =====
.\JFstgrab.Service.exe --demo                     # 本地测试
.\JFstgrab.Service.exe --config 192.168.1.100     # 设教师端IP
.\JFstgrab.Service.exe --deploy 192.168.1.100     # 一键部署(需管理员)
.\JFstgrab.Service.exe --status                   # 看当前配置
.\JFstgrab.Service.exe --console 192.168.1.100    # 控制台连指定教师端
.\JFstgrab.Service.exe --install                  # 只装服务
.\JFstgrab.Service.exe --uninstall                # 只卸服务

# ===== 教师端 =====
cd teacher-client && npm run dev                  # 跑起来
```

## 编译命令速查

```powershell
# 学生端
cd student-client
dotnet build -c Release
dotnet publish JFstgrab.Service -c Release -o publish/service --self-contained -r win-x64

# 教师端
cd teacher-client
npm run dev          # 改完看效果
npm run typecheck    # 只看有没有类型错误
```

改完学生端代码跑 `dotnet build` 就行，只有要给别人用才需要 `dotnet publish`。

---

[⬅ 返回文档首页](README.md) · [通信协议](protocol-spec.md) · [学生端模块](student-client-api.md) · [开发指南](dev-guide.md) · [GitHub](https://github.com/mierstan/JFstgrab)
