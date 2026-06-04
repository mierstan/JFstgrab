using System.Runtime.InteropServices;

namespace JFstgrab.Service;

/// <summary>
/// Win32 Native API 封装
/// 集中管理所有 P/Invoke 声明，方便维护
/// </summary>
internal static class NativeMethods
{
    /// <summary>锁定工作站（锁屏）</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool LockWorkStation();

    /// <summary>阻塞系统关机/注销</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShutdownBlockReasonCreate(IntPtr hWnd, [MarshalAs(UnmanagedType.LPWStr)] string reason);

    /// <summary>解除关机阻塞</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShutdownBlockReasonDestroy(IntPtr hWnd);

    /// <summary>退出 Windows（注销）</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ExitWindowsEx(uint uFlags, uint dwReason);

    public const uint EWX_LOGOFF = 0;
    public const uint EWX_REBOOT = 2;
    public const uint EWX_SHUTDOWN = 1;
    public const uint EWX_FORCE = 4;
}
