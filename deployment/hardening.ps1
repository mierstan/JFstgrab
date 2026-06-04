<#
.SYNOPSIS
    JFstgrab 系统加固与部署脚本
.DESCRIPTION
    在定制 Windows 镜像首次启动后自动运行，完成以下任务：
    1. 通过组策略/注册表禁用系统工具（任务管理器、CMD、注册表编辑器等）
    2. 精简系统（移除 Modern 应用）  
    3. 关闭 Windows Update
    4. 配置防火墙入站规则
    5. 注册 JFstgrab 学生端服务为自启动
    6. 保护 JFstgrab 注册表项权限

    注意：本脚本必须以 SYSTEM 权限运行（由 Autounattend.xml FirstLogonCommands 触发时
    已具备，或通过计划任务以 SYSTEM 账户运行）
#>

# 错误处理：脚本遇到错误时停止，但不要因个别不重要操作失败而中断
$ErrorActionPreference = "Continue"
$script:LogPath = "C:\JFstgrab\logs\deploy.log"

# 确保日志目录存在
New-Item -ItemType Directory -Force -Path "C:\JFstgrab\logs" | Out-Null

function Write-Log {
    param([string]$Message, [string]$Level = "INFO")
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    $line = "[$timestamp] [$Level] $Message"
    Add-Content -Path $script:LogPath -Value $line
    Write-Host $line
}

Write-Log "=== JFstgrab 系统加固脚本开始执行 ==="

# ============================================================
# 第一步：禁用系统工具（注册表方式，比组策略更不易被绕过）
# ============================================================
Write-Log "第一步：禁用系统工具..."

# 1.1 禁用任务管理器
# 策略路径: HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\System
# DisableTaskMgr = 1 禁用任务管理器
$regPath = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"
New-Item -Path $regPath -Force | Out-Null
Set-ItemProperty -Path $regPath -Name "DisableTaskMgr" -Value 1 -Type DWord
Write-Log "  - 已禁用任务管理器"

# 1.2 禁用注册表编辑器 (regedit.exe)
Set-ItemProperty -Path $regPath -Name "DisableRegistryTools" -Value 2 -Type DWord
# 值 2 = 禁用注册表编辑器且禁止.reg文件导入（仅管理员可通过.adm恢复）
Write-Log "  - 已禁用注册表编辑器"

# 1.3 禁用命令提示符 (cmd.exe)  
Set-ItemProperty -Path $regPath -Name "DisableCMD" -Value 2 -Type DWord
# 值 2 = 禁用命令提示符和批处理脚本
Write-Log "  - 已禁用命令提示符"

# 1.4 禁用控制面板和设置
Set-ItemProperty -Path $regPath -Name "NoControlPanel" -Value 1 -Type DWord
Write-Log "  - 已禁用控制面板"

# 1.5 禁止更改桌面壁纸/主题
$explorerPath = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer"
New-Item -Path $explorerPath -Force | Out-Null
Set-ItemProperty -Path $explorerPath -Name "NoActiveDesktopChanges" -Value 1 -Type DWord

# 1.6 禁用运行对话框 (Win+R)
Set-ItemProperty -Path $explorerPath -Name "NoRun" -Value 1 -Type DWord
Write-Log "  - 已禁用运行对话框"

# 1.7 移除开始菜单中的关机/重启按钮
Set-ItemProperty -Path $explorerPath -Name "NoClose" -Value 1 -Type DWord
Write-Log "  - 已隐藏关机选项"

# 1.8 禁用 Windows 安全中心（防止学生通过安全中心关闭防护）
$defenderPath = "HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender"
New-Item -Path $defenderPath -Force | Out-Null
Set-ItemProperty -Path $defenderPath -Name "DisableAntiSpyware" -Value 1 -Type DWord
Write-Log "  - 已禁用 Windows Defender（避免干扰）"

# 1.9 禁止访问磁盘驱动器
Set-ItemProperty -Path $explorerPath -Name "NoViewOnDrive" -Value 4 -Type DWord
# 4 = 禁用 C 盘，如需限制全部磁盘使用值 67108863
Write-Log "  - 已限制驱动器访问"

# ============================================================
# 第二步：系统精简 — 移除不需要的 Modern 应用
# ============================================================
Write-Log "第二步：精简系统..."

# 获取所有已安装的 AppX 包并移除非必要的
$appsToRemove = @(
    "Microsoft.BingWeather",
    "Microsoft.GetHelp",
    "Microsoft.Getstarted",
    "Microsoft.Messaging",
    "Microsoft.Microsoft3DViewer",
    "Microsoft.MicrosoftOfficeHub",
    "Microsoft.MicrosoftSolitaireCollection",
    "Microsoft.MixedReality.Portal",
    "Microsoft.Office.OneNote",
    "Microsoft.OneConnect",
    "Microsoft.People",
    "Microsoft.Print3D",
    "Microsoft.SkypeApp",
    "Microsoft.StorePurchaseApp",
    "Microsoft.Wallet",
    "Microsoft.WebMediaExtensions",
    "Microsoft.WebpImageExtension",
    "Microsoft.WindowsAlarms",
    "Microsoft.WindowsCalculator",
    "Microsoft.WindowsCamera",
    "Microsoft.WindowsCommunicationsApps",
    "Microsoft.WindowsFeedbackHub",
    "Microsoft.WindowsMaps",
    "Microsoft.WindowsSoundRecorder",
    "Microsoft.Xbox*",
    "Microsoft.ZuneMusic",
    "Microsoft.ZuneVideo"
)

foreach ($app in $appsToRemove) {
    try {
        Get-AppxPackage -Name $app -AllUsers | Remove-AppxPackage -ErrorAction SilentlyContinue
        Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -like $app } |
            Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue
    } catch { }
}
Write-Log "  - Modern 应用已清理"

# ============================================================
# 第三步：关闭 Windows Update
# ============================================================
Write-Log "第三步：关闭 Windows Update..."

# 通过注册表配置 Windows Update 策略为"通知但不下载"
$wuPath = "HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU"
New-Item -Path $wuPath -Force | Out-Null
Set-ItemProperty -Path $wuPath -Name "NoAutoUpdate" -Value 1 -Type DWord
Set-ItemProperty -Path $wuPath -Name "AUOptions" -Value 2 -Type DWord
# 2 = 下载前通知; 1 = 永不检查更新

# 禁用 Windows Update 服务
Stop-Service wuauserv -Force -ErrorAction SilentlyContinue
Set-Service wuauserv -StartupType Disabled -ErrorAction SilentlyContinue
Write-Log "  - Windows Update 已禁用"

# ============================================================
# 第四步：配置防火墙入站规则
# 仅允许教师端服务器 IP 访问必要端口
# ============================================================
Write-Log "第四步：配置防火墙..."

# 启用 Windows 防火墙（确保开启）
Set-NetFirewallProfile -Profile Domain,Public,Private -Enabled True

# 阻止所有入站连接（默认策略）
Set-NetFirewallProfile -Profile Domain,Public,Private -DefaultInboundAction Block

# 允许 WebSocket 通信端口 (9452) 出站（学生端主动连接教师端）
New-NetFirewallRule -DisplayName "JFstgrab WebSocket Out" `
    -Direction Outbound -Protocol TCP -LocalPort Any -RemotePort 9452 `
    -Action Allow -Profile Any 2>$null

# 允许 DNS 查询 (UDP 53) 出站
New-NetFirewallRule -DisplayName "JFstgrab DNS Out" `
    -Direction Outbound -Protocol UDP -RemotePort 53 `
    -Action Allow -Profile Any 2>$null

# 允许 DHCP (UDP 67-68) 出站
New-NetFirewallRule -DisplayName "JFstgrab DHCP Out" `
    -Direction Outbound -Protocol UDP -RemotePort 67,68 `
    -Action Allow -Profile Any 2>$null

Write-Log "  - 防火墙规则已配置"

# ============================================================
# 第五步：注册 JFstgrab 学生端服务
# ============================================================
Write-Log "第五步：注册 JFstgrab 服务..."

# 假设学生端文件已部署到 C:\JFstgrab\student\
$serviceExe = "C:\JFstgrab\student\JFstgrab.Service.exe"

if (Test-Path $serviceExe) {
    # 创建服务：自启动，SYSTEM 账户，失败自动重启
    $svcName = "JFstgrabSvc"
    
    # 先停止并删除已存在的服务
    sc.exe stop $svcName 2>$null
    sc.exe delete $svcName 2>$null
    Start-Sleep -Seconds 2

    # 使用 InstallUtil 或程序自身的 --install 参数
    & $serviceExe --install
    
    # 配置服务保护（禁止从服务管理器停止）
    # 通过 sc 命令设置安全描述符
    sc.exe sdset $svcName "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)S:(AU;FA;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;WD)"
    # 含义：SYSTEM=完全控制, BA(管理员)=读/写, IU(交互用户)=读/写, SU(服务)=读
    
    Write-Log "  - JFstgrab 服务已注册为自启动"
} else {
    Write-Log "  - 警告: 未找到 JFstgrab.Service.exe，跳过服务注册" "WARN"
}

# ============================================================
# 第六步：保护 JFstgrab 注册表项权限
# ============================================================
Write-Log "第六步：保护注册表项..."

$regKey = "HKLM:\SOFTWARE\JFstgrab"
New-Item -Path $regKey -Force | Out-Null

# 获取当前 ACL
$acl = Get-Acl -Path $regKey

# 禁用继承
$acl.SetAccessRuleProtection($true, $false)

# 设置仅 SYSTEM 和 Administrators 有权限
# 移除普通用户组的写权限
$usersRule = New-Object System.Security.AccessControl.RegistryAccessRule(
    "BUILTIN\Users", "FullControl", "ContainerInherit,ObjectInherit", "None", "Deny")
$acl.AddAccessRule($usersRule)

Set-Acl -Path $regKey -AclObject $acl
Write-Log "  - 注册表项权限已锁定"

# ============================================================
# 第七步：创建计划任务 — 确保 JFstgrab 托盘随用户登录启动
# ============================================================
Write-Log "第七步：创建托盘自启动计划任务..."

$trayExe = "C:\JFstgrab\student\JFstgrab.Tray.exe"
if (Test-Path $trayExe) {
    # 删除已存在的任务
    schtasks /delete /tn "JFstgrab Tray" /f 2>$null

    # 创建登录时触发的计划任务（以当前用户身份运行）
    schtasks /create /tn "JFstgrab Tray" `
        /tr "`"$trayExe`"" `
        /sc ONLOGON `
        /ru "Student" `
        /rl HIGHEST `
        /f
    Write-Log "  - 托盘自启动任务已创建"
}

# ============================================================
# 第八步：系统最终设置
# ============================================================
Write-Log "第八步：最终设置..."

# 禁止系统休眠
powercfg /h off
powercfg /change monitor-timeout-ac 30
powercfg /change standby-timeout-ac 0
Write-Log "  - 电源选项已配置（不休眠）"

# 设置登录壁纸或替换为纯色（可选）
# reg add "HKCU\Control Panel\Desktop" /v Wallpaper /d "" /f

Write-Log "=== JFstgrab 系统加固脚本执行完毕 ==="
Write-Log "系统将在 5 秒后自动重启以应用所有更改..."
shutdown /r /t 5
