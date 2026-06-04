@echo off
chcp 65001 >nul
title JFstgrab 学生端 — 一键部署

echo ============================================
echo   JFstgrab 学生端 — 一键部署 (双击运行)
echo ============================================
echo.
echo   如果部署失败，请右键本文件"以管理员身份运行"
echo.

:: 默认教师端地址，改下面这行就行
set TEACHER_IP=192.168.1.100
set TEACHER_PORT=9452

:: 找 exe
for /r %%f in (JFstgrab.Service.exe) do set EXE=%%f
if "%EXE%"=="" (
    echo [错误] 当前目录下找不到 JFstgrab.Service.exe
    echo 请把此 bat 放在学生端发布目录下
    pause
    exit /b 1
)

echo   教师端: %TEACHER_IP%:%TEACHER_PORT%
echo   程序: %EXE%
echo.

:: 写 config.json
echo {"teacher_address":"%TEACHER_IP%","teacher_port":%TEACHER_PORT%} > "%~dp0config.json"
echo [1/3] config.json 已创建

:: 部署
echo [2/3] 安装服务...
"%EXE%" --deploy %TEACHER_IP% %TEACHER_PORT%

:: 验证
echo.
echo [3/3] 验证服务状态...
sc query JFstgrabSvc | find "RUNNING" >nul
if %errorlevel%==0 (
    echo   部署成功！服务正在运行。
) else (
    echo   服务可能未启动，请查看事件日志。
)

echo.
echo 按任意键退出...
pause >nul
