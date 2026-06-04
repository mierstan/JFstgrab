# JFstgrab 学生端 — 一键部署 PowerShell 脚本
# 用法: 右键"以管理员身份运行 PowerShell"，然后执行此脚本
# 或者: powershell -ExecutionPolicy Bypass -File deploy.ps1 -TeacherIp 192.168.1.100

param(
    [Parameter(Mandatory=$false)]
    [string]$TeacherIp = "192.168.1.100",

    [Parameter(Mandatory=$false)]
    [int]$TeacherPort = 9452
)

Write-Host "============================================"
Write-Host "  JFstgrab 学生端 — 一键部署"
Write-Host "============================================"
Write-Host "  教师端: ${TeacherIp}:${TeacherPort}"
Write-Host "  当前目录: $(Get-Location)"
Write-Host ""

# 检查管理员权限
if (-NOT ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole] "Administrator")) {
    Write-Host "[错误] 需要管理员权限，请以管理员身份运行 PowerShell" -ForegroundColor Red
    Write-Host "按任意键退出..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    exit 1
}

# 查找 JFstgrab.Service.exe
$exe = Get-ChildItem -Path "." -Filter "JFstgrab.Service.exe" -Recurse | Select-Object -First 1
if (-not $exe) {
    Write-Host "[错误] 当前目录下找不到 JFstgrab.Service.exe" -ForegroundColor Red
    Write-Host "请把此脚本放在学生端发布目录 (publish/service/) 下运行"
    Write-Host "按任意键退出..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    exit 1
}

$exePath = $exe.FullName
$exeDir = Split-Path $exePath -Parent
Write-Host "  程序路径: $exeDir"

# 1. 写 config.json
Write-Host ""
Write-Host "[1/5] 写入配置文件..."
$config = @{
    teacher_address = $TeacherIp
    teacher_port = $TeacherPort
}
$config | ConvertTo-Json | Set-Content -Path (Join-Path $exeDir "config.json") -Encoding UTF8
Write-Host "  config.json 已创建: $TeacherIp`:$TeacherPort"

# 2. 写注册表（服务模式下备读）
Write-Host "[2/5] 写入注册表..."
$regPath = "HKLM:\SOFTWARE\JFstgrab\Config"
New-Item -Path $regPath -Force | Out-Null
Set-ItemProperty -Path $regPath -Name "ServerAddress" -Value $TeacherIp
Set-ItemProperty -Path $regPath -Name "ServerPort" -Value $TeacherPort -Type DWord
Write-Host "  注册表已配置"

# 3. 停旧服务
Write-Host "[3/5] 停止旧服务（如果存在）..."
sc.exe stop JFstgrabSvc 2>$null
Start-Sleep -Seconds 2

# 4. 安装服务
Write-Host "[4/5] 安装服务..."
$result = & $exePath --install 2>&1
Write-Host "  $result"

# 5. 启动服务
Write-Host "[5/5] 启动服务..."
sc.exe start JFstgrabSvc 2>&1
Start-Sleep -Seconds 3

# 验证
Write-Host ""
Write-Host "============================================"
$svc = sc.exe query JFstgrabSvc 2>&1
if ($svc -match "RUNNING") {
    Write-Host "  部署成功！服务正在运行。" -ForegroundColor Green
    Write-Host "  教师端地址: ws://${TeacherIp}:${TeacherPort}"
} else {
    Write-Host "  部署可能有问题，请检查：" -ForegroundColor Yellow
    Write-Host "  1. 事件查看器 > Windows 日志 > 应用程序"
    Write-Host "  2. $exeDir\..\..\..\logs (如果有)"
    Write-Host "  $svc"
}

Write-Host "============================================"
Write-Host ""
Write-Host "按任意键退出..."
$null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
