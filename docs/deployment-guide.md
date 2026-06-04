# 部署到机房

## 学生端安装

### 手动安装

```powershell
# 把编译好的文件拷过去
Copy-Item -Recurse publish\service\* \\学生机IP\C$\JFstgrab\student\

# 配教师端地址
reg add "HKLM\SOFTWARE\JFstgrab\Config" /v ServerAddress /t REG_SZ /d "192.168.1.100" /f

# 装服务
\\学生机IP\C$\JFstgrab\student\JFstgrab.Service.exe --install

# 启动
sc \\学生机IP start JFstgrabSvc
```

### 查验

```powershell
sc \\学生机IP query JFstgrabSvc
# 应该显示 RUNNING
```

---

## 教师端部署

### 开发模式直接跑

```powershell
cd teacher-client
npm run dev
```

### 打包给别人用

```powershell
npm run build
npm run pack
# release\ 目录里找安装包
```

---

## 网络要求

- 教师端和学生端要在同一个局域网，能互相 ping 通
- 教师端防火墙要放行 TCP 9452 端口入站
- 学生端不用放行任何端口（主动连教师端）

放行命令：`netsh advfirewall firewall add rule name="JFstgrab Teacher" dir=in protocol=tcp localport=9452 action=allow`

---

## 镜像批量部署

### 做黄金镜像

1. 装一台裸 Windows 10/11 LTSC
2. 把 JFstgrab 文件拷到 `C:\JFstgrab\`
3. 跑 `hardening.ps1` 加固系统、注册服务
4. 确认一切正常后跑 sysprep 封装

### hardening.ps1 干了什么

- 禁用任务管理器、注册表编辑器、cmd、控制面板
- 卸载没用的 Modern 应用
- 停 Windows Update
- 配防火墙规则
- 装 JFstgrab 服务，设自启动
- 锁 JFstgrab 注册表项权限

### sysprep 封装

运行 `sysprep.ps1 -Action Capture`，按提示操作：
1. 执行 sysprep /generalize（系统关机）
2. 从 WinPE U 盘启动
3. 运行 DISM 捕获 WIM 镜像

### 批量部署

方法一：U 盘 WinPE + DISM
```
diskpart → 分区
dism /Apply-Image → 写镜像
bcdboot → 修复引导
```

方法二：WDS / MDT（Windows 部署服务），适合大量机器

方法三：FOG Project（开源免费，Linux 服务器）

### 部署完检查

```powershell
sc query JFstgrabSvc                          # 服务在不在
Get-Process JFstgrab*                          # 进程在不在
```

试一下 Win+R 能不能开（应该开不了），Ctrl+Shift+Esc 能不能出任务管理器（应该出不了）。

---

## 卸载学生端

三种途径：

1. 教师端远程发 uninstall 指令
2. 学生机托盘输密码 586653 → 调试窗口 → 完全卸载
3. 手动 `sc stop JFstgrabSvc && sc delete JFstgrabSvc && netsh advfirewall reset`

---

## 注意事项

- 学生端服务以 SYSTEM 权限跑才有完整功能（防火墙、WMI 需要权限）
- 内核驱动要 EV 签名才能装，驱动框架代码仅供参考
- 网站过滤基于 hosts 文件，学生用 DNS over HTTPS (DoH) 可能绕过
- 保留一个本地管理员账户和 WinPE U 盘用于应急恢复
- 网络操作（断网、白名单）依赖 netsh，确保 Windows 防火墙服务不会被人关了

---

[⬅ 返回文档首页](README.md) · [开发指南](dev-guide.md) · [教师端操作](teacher-client-guide.md) · [维护手册](maintenance.md) · [GitHub](https://github.com/mierstan/JFstgrab)
