using System.Diagnostics;
using System.ServiceProcess;
using System.Runtime.InteropServices;

namespace JFstgrab.Service;

/// <summary>
/// 服务安装器 — 将学生端程序注册/卸载为 Windows Service
/// 设置自启动、失败恢复、保护级别
/// </summary>
public static class ServiceInstaller
{
    // P/Invoke：调用 sc.exe 是不可靠的，这里使用托管 API 操作服务

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern IntPtr OpenSCManager(string? lpMachineName, string? lpDatabaseName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern IntPtr CreateService(
        IntPtr hSCManager, string lpServiceName, string lpDisplayName,
        uint dwDesiredAccess, uint dwServiceType, uint dwStartType,
        uint dwErrorControl, string lpBinaryPathName, string? lpLoadOrderGroup,
        IntPtr lpdwTagId, string? lpDependencies, string? lpServiceStartName,
        string? lpPassword);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern IntPtr OpenService(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DeleteService(IntPtr hService);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool ChangeServiceConfig2(IntPtr hService, uint dwInfoLevel, IntPtr lpInfo);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);

    private const uint SC_MANAGER_ALL_ACCESS = 0xF003F;
    private const uint SERVICE_ALL_ACCESS = 0xF01FF;
    private const uint SERVICE_WIN32_OWN_PROCESS = 0x10;
    private const uint SERVICE_AUTO_START = 0x2;
    private const uint SERVICE_ERROR_SEVERE = 0x2;
    private const uint SERVICE_CONFIG_FAILURE_ACTIONS = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SC_ACTION
    {
        public int Type;
        public uint Delay;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SERVICE_FAILURE_ACTIONS
    {
        public uint dwResetPeriod;
        public string? lpRebootMsg;
        public string? lpCommand;
        public uint cActions;
        public IntPtr lpsaActions;
    }

    /// <summary>安装服务并配置自动恢复</summary>
    public static void Install(string serviceName, string displayName, string description)
    {
        var exePath = Environment.ProcessPath!;

        var hSCM = OpenSCManager(null, null, SC_MANAGER_ALL_ACCESS);
        if (hSCM == IntPtr.Zero)
            throw new SystemException($"无法打开服务控制管理器: {Marshal.GetLastWin32Error()}");

        try
        {
            var hSvc = CreateService(hSCM, serviceName, displayName,
                SERVICE_ALL_ACCESS, SERVICE_WIN32_OWN_PROCESS,
                SERVICE_AUTO_START, SERVICE_ERROR_SEVERE,
                exePath, null, IntPtr.Zero, null, "LocalSystem", null);

            if (hSvc == IntPtr.Zero)
            {
                var err = Marshal.GetLastWin32Error();
                if (err == 1073) throw new InvalidOperationException("服务已存在，请先卸载");
                throw new SystemException($"创建服务失败: {err}");
            }

            try
            {
                // 设置失败恢复策略：第一次失败重启服务，之后重启计算机
                var actions = new SC_ACTION[3];
                actions[0].Type = 0; // SC_ACTION_RESTART
                actions[0].Delay = 60000; // 1分钟
                actions[1].Type = 0; // SC_ACTION_RESTART
                actions[1].Delay = 60000;
                actions[2].Type = 2; // SC_ACTION_REBOOT
                actions[2].Delay = 60000;

                var ptr = Marshal.AllocHGlobal(Marshal.SizeOf<SC_ACTION>() * 3);
                Marshal.StructureToPtr(actions[0], ptr, false);
                Marshal.StructureToPtr(actions[1], ptr + Marshal.SizeOf<SC_ACTION>(), false);
                Marshal.StructureToPtr(actions[2], ptr + Marshal.SizeOf<SC_ACTION>() * 2, false);

                var failureActions = new SERVICE_FAILURE_ACTIONS
                {
                    dwResetPeriod = 86400, // 24小时重置计数
                    cActions = 3,
                    lpsaActions = ptr
                };

                var faPtr = Marshal.AllocHGlobal(Marshal.SizeOf<SERVICE_FAILURE_ACTIONS>());
                Marshal.StructureToPtr(failureActions, faPtr, false);
                ChangeServiceConfig2(hSvc, SERVICE_CONFIG_FAILURE_ACTIONS, faPtr);

                Marshal.FreeHGlobal(ptr);
                Marshal.FreeHGlobal(faPtr);
            }
            finally { CloseServiceHandle(hSvc); }

            Console.WriteLine($"服务 '{serviceName}' 安装成功。启动类型: 自动, 恢复策略: 自动重启");
        }
        finally { CloseServiceHandle(hSCM); }
    }

    /// <summary>卸载服务</summary>
    public static void Uninstall(string serviceName)
    {
        var hSCM = OpenSCManager(null, null, SC_MANAGER_ALL_ACCESS);
        if (hSCM == IntPtr.Zero)
            throw new SystemException($"无法打开服务控制管理器: {Marshal.GetLastWin32Error()}");

        try
        {
            var hSvc = OpenService(hSCM, serviceName, SERVICE_ALL_ACCESS);
            if (hSvc == IntPtr.Zero)
                throw new SystemException($"服务不存在: {Marshal.GetLastWin32Error()}");

            try
            {
                if (!DeleteService(hSvc))
                    throw new SystemException($"删除服务失败: {Marshal.GetLastWin32Error()}");
            }
            finally { CloseServiceHandle(hSvc); }

            Console.WriteLine($"服务 '{serviceName}' 卸载成功。");
        }
        finally { CloseServiceHandle(hSCM); }
    }
}
