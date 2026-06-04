<#
.SYNOPSIS
    JFstgrab 镜像封装与批量部署脚本
.DESCRIPTION
    用于将配置好的 Windows 系统通过 sysprep 封装为 WIM 镜像，
    并通过 U 盘或 PXE 网络批量部署到机房所有机器

    用法：
    1. 在已配置好的黄金镜像机器上运行：
       .\sysprep.ps1 -Action Capture -ImagePath D:\JFstgrab_Gold.wim
    2. 将 WIM 文件部署到目标机器：
       .\sysprep.ps1 -Action Deploy -ImagePath D:\JFstgrab_Gold.wim

    依赖：需要安装 Windows ADK (Assessment and Deployment Kit)
#>

param(
    [Parameter(Mandatory=$true)]
    [ValidateSet("Capture", "Deploy", "CreateISO")]
    [string]$Action,

    [Parameter(Mandatory=$false)]
    [string]$ImagePath = "C:\JFstgrab\images\JFstgrab_Gold.wim",

    [Parameter(Mandatory=$false)]
    [string]$ISOPath = "C:\JFstgrab\images\JFstgrab_Win10_LTSC.iso"
)

$ErrorActionPreference = "Stop"
$script:LogFile = "C:\JFstgrab\logs\sysprep.log"

function Write-Log {
    param([string]$Message, [string]$Level = "INFO")
    $line = "[$((Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))] [$Level] $Message"
    Add-Content -Path $script:LogFile -Value $line
    Write-Host $line
}

# ============================================================
# 检查 Windows ADK 是否已安装
# ============================================================
function Test-ADKInstalled {
    $adkPath = "C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools"
    return Test-Path $adkPath
}

# 定位 DISM 工具路径
function Find-DismPath {
    $paths = @(
        "C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\DISM\dism.exe",
        "$env:SystemRoot\System32\dism.exe"
    )
    foreach ($p in $paths) {
        if (Test-Path $p) { return $p }
    }
    throw "未找到 DISM 工具，请确保已安装 Windows ADK 或系统包含 DISM"
}

# ============================================================
# Capture 操作：封装当前系统为 WIM 镜像
# ============================================================
function Invoke-Capture {
    param([string]$WimPath)

    Write-Log "开始封装系统镜像..." "STEP"
    Write-Log "警告：此操作会执行 sysprep /generalize，系统将被重置！"

    # 确认操作
    $confirm = Read-Host "确定要继续吗？输入 YES 确认"
    if ($confirm -ne "YES") {
        Write-Log "用户取消操作"
        return
    }

    $imageDir = Split-Path $WimPath -Parent
    New-Item -ItemType Directory -Force -Path $imageDir | Out-Null

    # 步骤 1：确保 JFstgrab 学生端文件已准备就绪
    Write-Log "步骤 1: 准备 JFstgrab 部署文件..."
    $sourceDir = "E:\ASUS\Documents\coding\JFstgrab\JFstgrab"
    if (Test-Path $sourceDir) {
        Copy-Item -Path $sourceDir -Destination "C:\JFstgrab" -Recurse -Force
        Write-Log "  - 部署文件已复制到 C:\JFstgrab"
    }

    # 步骤 2：将 Autounattend.xml 复制到正确的 sysprep 位置
    Write-Log "步骤 2: 准备应答文件..."
    $unattendSource = "C:\JFstgrab\deployment\Autounattend.xml"
    $unattendDest = "$env:SystemRoot\System32\Sysprep\unattend.xml"
    if (Test-Path $unattendSource) {
        Copy-Item -Path $unattendSource -Destination $unattendDest -Force
        Write-Log "  - 应答文件已就位"
    }

    # 步骤 3：运行 sysprep /generalize
    # /generalize: 移除系统特定信息（SID、驱动等）
    # /oobe: 下次启动进入 OOBE 欢迎界面
    # /shutdown: 完成后关机（而非重启）
    # /unattend: 指定应答文件路径
    Write-Log "步骤 3: 执行 sysprep /generalize..."
    $sysprepArgs = "/generalize /oobe /shutdown /unattend:$unattendDest"
    $sysprep = "$env:SystemRoot\System32\Sysprep\sysprep.exe"

    Write-Log "  系统即将执行 sysprep 并关机。"
    Write-Log "  关机后请使用 WinPE 启动盘进入系统，然后运行 DISM 捕获镜像。"

    # 实际上 sysprep 需要管理员确认，此处提供手动操作指引
    Write-Log ""
    Write-Log "=== 手动操作指引 ==="
    Write-Log "1. 以管理员身份运行以下命令："
    Write-Log "   & '$sysprep' $sysprepArgs"
    Write-Log ""
    Write-Log "2. 系统关机后，从 WinPE U盘启动"
    Write-Log "3. 在 WinPE 命令提示符中运行："
    Write-Log "   dism /Capture-Image /ImageFile:$WimPath /CaptureDir:C:\ /Name:`"JFstgrab_Win10`" /Compress:max"
    Write-Log ""
    Write-Log "4. 镜像捕获完成后，WIM 文件位于: $WimPath"
    Write-Log "   该文件即为可部署的黄金镜像"
    Write-Log "===================="

    # 自动执行 sysprep
    try {
        Start-Process -FilePath $sysprep -ArgumentList $sysprepArgs -Wait -NoNewWindow
        Write-Log "sysprep 执行成功，系统正在关机..."
    } catch {
        Write-Log "sysprep 执行失败: $_" "ERROR"
        Write-Log "请手动在管理员命令行中执行: $sysprep $sysprepArgs"
    }
}

# ============================================================
# Deploy 操作：将 WIM 镜像部署到目标机器
# ============================================================
function Invoke-Deploy {
    param([string]$WimPath)

    Write-Log "开始部署镜像到目标机器..." "STEP"

    if (!(Test-Path $WimPath)) {
        Write-Log "错误：找不到镜像文件 $WimPath" "ERROR"
        return
    }

    Write-Log "=== 磁盘准备 ==="
    Write-Log "请手动准备目标磁盘分区："
    Write-Log "  diskpart"
    Write-Log "    select disk 0"
    Write-Log "    clean           # 清空磁盘"
    Write-Log "    convert gpt     # 转换为 GPT"
    Write-Log "    create partition efi size=100"
    Write-Log "    format quick fs=fat32 label=System"
    Write-Log "    assign letter=S"
    Write-Log "    create partition msr size=16"
    Write-Log "    create partition primary"
    Write-Log "    format quick fs=ntfs label=Windows"
    Write-Log "    assign letter=W"
    Write-Log "    exit"
    Write-Log ""
    Write-Log "=== 部署镜像 ==="
    Write-Log "在 WinPE 命令提示符中运行："
    $dismPath = Find-DismPath
    Write-Log "  & '$dismPath' /Apply-Image /ImageFile:`"$WimPath`" /Index:1 /ApplyDir:W:"

    Write-Log ""
    Write-Log "=== 引导修复 ==="
    Write-Log "  bcdboot W:\Windows /s S: /f UEFI"
    Write-Log ""
    Write-Log "部署完成后，移除 WinPE U盘，从硬盘启动即可。"
    Write-Log "系统将按 Autounattend.xml 自动完成 OOBE 设置。"

    # 尝试自动执行（如果当前在 WinPE 环境）
    try {
        $diskInfo = Get-Disk -Number 0 -ErrorAction Stop
        if ($diskInfo.PartitionStyle -eq 'GPT') {
            Write-Log "检测到已有 GPT 分区，尝试直接部署..."
            # 这里省略了复杂的自动分区逻辑，生产环境建议使用 MDT/SCCM
        }
    } catch {
        Write-Log "当前不在 WinPE 环境或缺乏必要权限，请手动执行上述命令。"
    }
}

# ============================================================
# CreateISO 操作：使用 WIM 创建可启动 ISO（含 WinPE）
# ============================================================
function Invoke-CreateISO {
    param([string]$IsoOutputPath)

    Write-Log "开始创建可启动 ISO..." "STEP"

    if (!(Test-ADKInstalled)) {
        Write-Log "错误：需要安装 Windows ADK 才能创建 ISO" "ERROR"
        Write-Log "下载地址: https://learn.microsoft.com/zh-cn/windows-hardware/get-started/adk-install"
        return
    }

    # 1. 创建 WinPE 工作目录
    $winpeDir = "C:\JFstgrab\winpe"
    New-Item -ItemType Directory -Force -Path $winpeDir | Out-Null

    # 2. 复制 WinPE 文件
    Write-Log "步骤 1: 复制 WinPE 基础文件..."
    $adkPath = "C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit"
    & "$adkPath\Windows Preinstallation Environment\copype.cmd" amd64 "$winpeDir\media"

    # 3. 将 WIM 镜像复制到 WinPE media 目录
    Write-Log "步骤 2: 复制 WIM 镜像..."
    Copy-Item -Path $ImagePath -Destination "$winpeDir\media\sources\install.wim" -Force

    # 4. 创建 ISO
    Write-Log "步骤 3: 生成 ISO 文件..."
    $oscdimgPath = "$adkPath\Deployment Tools\amd64\Oscdimg\oscdimg.exe"
    $isoOutputRoot = Split-Path $IsoOutputPath -Parent
    New-Item -ItemType Directory -Force -Path $isoOutputRoot | Out-Null

    & $oscdimgPath -m -o -u2 -udfver102 -bootdata:"2#p0,e,b$winpeDir\fwfiles\etfsboot.com#pEF,e,b$winpeDir\fwfiles\efisys.bin" `
        "$winpeDir\media" $IsoOutputPath

    Write-Log "ISO 文件已生成: $IsoOutputPath"
    Write-Log "可使用 Rufus 等工具将 ISO 写入 U盘，或通过 PXE 服务器分发。"

    # 清理 WinPE 临时文件
    Remove-Item -Path $winpeDir -Recurse -Force -ErrorAction SilentlyContinue
}

# ============================================================
# ============================================================
# 主入口
# ============================================================
New-Item -ItemType Directory -Force -Path "C:\JFstgrab\logs" | Out-Null
New-Item -ItemType Directory -Force -Path (Split-Path $ImagePath -Parent) | Out-Null

switch ($Action) {
    "Capture"   { Invoke-Capture -WimPath $ImagePath }
    "Deploy"    { Invoke-Deploy -WimPath $ImagePath }
    "CreateISO" { Invoke-CreateISO -IsoOutputPath $ISOPath }
}

Write-Log "操作完成。"
