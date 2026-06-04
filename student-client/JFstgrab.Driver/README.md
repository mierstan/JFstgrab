# JFstgrab 内核驱动编译与部署说明

本目录包含 JFstgrab 内核驱动的框架代码 (`DriverEntry.c`)。

## 编译要求

1. **Windows Driver Kit (WDK)** 10.0.22621 或更高版本
2. **Visual Studio 2022** 配合 WDK 扩展
3. **EV 代码签名证书** — Windows 10/11 强制要求驱动签名

## 编译步骤

```batch
# 在 Visual Studio Developer Command Prompt 中
cd student-client\JFstgrab.Driver
msbuild JFstgrab.Driver.vcxproj /p:Configuration=Release /p:Platform=x64
```

## 部署步骤

```powershell
# 1. 复制编译后的 .sys 文件到目标计算机
# 2. 创建并启动驱动服务
sc create JFstgrabDrv type=kernel start=auto binPath="C:\JFstgrab\driver\jfstgrab.sys"
sc start JFstgrabDrv

# 3. 验证驱动是否加载
sc query JFstgrabDrv
```

## 与用户态服务协作

用户态服务通过 DeviceIoControl 与驱动通信：

```csharp
// 打开驱动设备
var handle = CreateFile("\\\\.\\JFstgrabDrv", ...);

// 设置黑/白名单模式
byte mode = 0; // 0 = 黑名单, 1 = 白名单
DeviceIoControl(handle, IOCTL_JF_SET_MODE, ref mode, ...);

// 添加进程到黑名单
string processName = "notepad.exe";
DeviceIoControl(handle, IOCTL_JF_ADD_BLACKLIST, processName, ...);
```

## 注意事项

- 驱动开发需要深入理解 Windows 内核编程
- 错误的内核代码会导致系统蓝屏 (BSOD)
- 建议在 VM 中充分测试后再部署到物理机
- 驱动卸载前必须先取消注册回调：`PsSetCreateProcessNotifyRoutine(callback, TRUE)`
