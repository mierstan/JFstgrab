/*
 * JFstgrab 内核驱动框架 (Kernel Driver Framework)
 *
 * ===== 说明 =====
 * 本文件提供内核级进程拦截的核心代码框架。
 * 
 * 实现原理：
 * - 注册 PsSetCreateProcessNotifyRoutine 回调，
 *   在进程创建时（进程已创建但主线程尚未执行）收到通知
 * - 在回调中检查进程名/路径是否匹配黑/白名单
 * - 若需阻止，通过 ZwTerminateProcess 终止进程
 * 
 * ===== 部署要求 =====
 * - 需要使用 Windows Driver Kit (WDK) 编译
 * - 驱动文件需要 EV 代码签名证书（Windows 10+ 强制要求）
 * - 通过 sc.exe 安装: sc create JFstgrabDrv type=kernel binPath="路径\jfstgrab.sys"
 * - 启动: sc start JFstgrabDrv
 * 
 * ===== 与用户态通信 =====
 * - 驱动通过 IOCtl 接口与用户态服务通信
 * - 用户态发送黑/白名单列表到驱动
 * - 驱动将拦截日志推送到用户态
 * 
 * ===== 注意事项 =====
 * - 此代码为框架级，编译前需补充完整 WDK 头文件和链接库
 * - 务必处理 IRQL 级别（回调在 PASSIVE_LEVEL，但某些操作有 IRQL 要求）
 * - 生产环境需要充分测试稳定性，避免蓝屏
 */

/*
#include <ntddk.h>
#include <wdf.h>

// 设备名和符号链接
#define DEVICE_NAME       L"\\Device\\JFstgrabDrv"
#define SYMLINK_NAME      L"\\DosDevices\\JFstgrabDrv"
#define DRIVER_TAG        'garJ'  // "Jfstgrab" 的逆序 4 字节

// 黑名单最大条目数
#define MAX_BLACKLIST_ENTRIES   256
#define MAX_PATH_LEN            260

// ------------------------------------------------------------
// 全局状态
// ------------------------------------------------------------
typedef struct _DRIVER_CONTEXT {
    PDEVICE_OBJECT  DeviceObject;                           // 设备对象
    BOOLEAN         EnableBlocking;                         // 是否启用拦截
    BOOLEAN         IsWhitelistMode;                        // TRUE=白名单, FALSE=黑名单
    ULONG           BlacklistCount;                         // 黑名单条目数
    WCHAR           Blacklist[MAX_BLACKLIST_ENTRIES][MAX_PATH_LEN]; // 进程名列表
    FAST_MUTEX      ListLock;                               // 保护名单的互斥锁
    BOOLEAN         Initialized;
} DRIVER_CONTEXT, *PDRIVER_CONTEXT;

static DRIVER_CONTEXT g_Ctx = { 0 };

// ------------------------------------------------------------
// 进程创建回调 — 核心拦截逻辑
// ------------------------------------------------------------
// 说明：
// 当任何进程被创建时，Windows 内核调用此回调。
// 此时进程对象已创建，EPROCESS 已分配，但主线程尚未开始执行。
// 如果在此时终止进程，用户态代码完全不会运行。
// 
// 参数：
//   ParentId  - 父进程 PID
//   ProcessId - 新进程 PID
//   Create    - TRUE=创建, FALSE=终止（我们只处理创建）
// ------------------------------------------------------------
VOID ProcessNotifyCallback(
    _In_ HANDLE ParentId,
    _In_ HANDLE ProcessId,
    _In_ BOOLEAN Create)
{
    UNREFERENCED_PARAMETER(ParentId);

    // 只处理进程创建事件
    if (!Create) return;
    if (!g_Ctx.EnableBlocking || !g_Ctx.Initialized) return;

    PEPROCESS Process = NULL;
    NTSTATUS status = PsLookupProcessByProcessId(ProcessId, &Process);
    if (!NT_SUCCESS(status) || Process == NULL) return;

    // 获取进程映像文件名（例如 "notepad.exe"）
    // 注意：在进程创建早期，SectionObject 可能尚未建立，
    // 此时 PsGetProcessImageFileName 返回空串或驱动名
    UCHAR* imageFileName = (UCHAR*)PsGetProcessImageFileName(Process);
    if (imageFileName == NULL) {
        ObDereferenceObject(Process);
        return;
    }

    // 将宽字符转为 ANSI 方便比较（简化版本）
    // 生产环境应使用 RtlCompareUnicodeString 或宽字符直接比较
    UNICODE_STRING imageName;
    RtlInitUnicodeString(&imageName, (PCWSTR)imageFileName);

    BOOLEAN shouldBlock = FALSE;

    ExAcquireFastMutex(&g_Ctx.ListLock);

    if (g_Ctx.IsWhitelistMode) {
        // 白名单模式：不在列表中的一律阻止
        shouldBlock = TRUE;
        for (ULONG i = 0; i < g_Ctx.BlacklistCount; i++) {
            UNICODE_STRING entry;
            RtlInitUnicodeString(&entry, g_Ctx.Blacklist[i]);
            if (RtlEqualUnicodeString(&imageName, &entry, TRUE)) {
                shouldBlock = FALSE;  // 在白名单中，放行
                break;
            }
        }
    }
    else {
        // 黑名单模式：在列表中的才阻止
        for (ULONG i = 0; i < g_Ctx.BlacklistCount; i++) {
            UNICODE_STRING entry;
            RtlInitUnicodeString(&entry, g_Ctx.Blacklist[i]);
            if (RtlEqualUnicodeString(&imageName, &entry, TRUE)) {
                shouldBlock = TRUE;
                break;
            }
        }
    }

    ExReleaseFastMutex(&g_Ctx.ListLock);

    // 执行阻止操作：调用 ZwTerminateProcess 终止进程
    if (shouldBlock) {
        HANDLE hProcess = NULL;
        OBJECT_ATTRIBUTES objAttr;
        CLIENT_ID clientId;

        InitializeObjectAttributes(&objAttr, NULL, OBJ_KERNEL_HANDLE, NULL, NULL);
        clientId.UniqueProcess = ProcessId;
        clientId.UniqueThread = NULL;

        status = ZwOpenProcess(&hProcess, PROCESS_TERMINATE, &objAttr, &clientId);
        if (NT_SUCCESS(status)) {
            // 使用 STATUS_ACCESS_DENIED 作为退出码，
            // 这样用户态看到的错误是 "拒绝访问"
            ZwTerminateProcess(hProcess, STATUS_ACCESS_DENIED);
            ZwClose(hProcess);

            DbgPrint("[JFstgrabDrv] 已阻止进程: %wZ (PID: %lu)\n",
                     &imageName, (ULONG)(ULONG_PTR)ProcessId);
        }
    }

    ObDereferenceObject(Process);
}

// ------------------------------------------------------------
// 注册/取消注册进程回调
// ------------------------------------------------------------
NTSTATUS RegisterProcessCallback(VOID)
{
    return PsSetCreateProcessNotifyRoutine(ProcessNotifyCallback, FALSE);
    // FALSE = 注册回调, TRUE = 取消注册
}

NTSTATUS UnregisterProcessCallback(VOID)
{
    return PsSetCreateProcessNotifyRoutine(ProcessNotifyCallback, TRUE);
}

// ------------------------------------------------------------
// IOCTL 处理 — 与用户态通信
// ------------------------------------------------------------
#define IOCTL_JF_SET_MODE         CTL_CODE(FILE_DEVICE_UNKNOWN, 0x800, METHOD_BUFFERED, FILE_ANY_ACCESS)
#define IOCTL_JF_ADD_BLACKLIST    CTL_CODE(FILE_DEVICE_UNKNOWN, 0x801, METHOD_BUFFERED, FILE_ANY_ACCESS)
#define IOCTL_JF_CLEAR_LIST       CTL_CODE(FILE_DEVICE_UNKNOWN, 0x802, METHOD_BUFFERED, FILE_ANY_ACCESS)
#define IOCTL_JF_GET_STATS        CTL_CODE(FILE_DEVICE_UNKNOWN, 0x803, METHOD_BUFFERED, FILE_ANY_ACCESS)

NTSTATUS DeviceIoControlHandler(
    _In_ PDEVICE_OBJECT DeviceObject,
    _In_ PIRP Irp)
{
    UNREFERENCED_PARAMETER(DeviceObject);

    PIO_STACK_LOCATION irpSp = IoGetCurrentIrpStackLocation(Irp);
    NTSTATUS status = STATUS_SUCCESS;
    ULONG_PTR info = 0;

    switch (irpSp->Parameters.DeviceIoControl.IoControlCode)
    {
    case IOCTL_JF_SET_MODE:
        // 输入：1字节, 0=黑名单模式, 1=白名单模式
        if (irpSp->Parameters.DeviceIoControl.InputBufferLength >= 1) {
            UCHAR mode = *(PUCHAR)Irp->AssociatedIrp.SystemBuffer;
            ExAcquireFastMutex(&g_Ctx.ListLock);
            g_Ctx.IsWhitelistMode = (mode != 0);
            ExReleaseFastMutex(&g_Ctx.ListLock);
        }
        break;

    case IOCTL_JF_ADD_BLACKLIST:
        // 输入：WCHAR[] 进程名（以\0结尾），最大MAX_PATH_LEN字符
        {
            PWCHAR name = (PWCHAR)Irp->AssociatedIrp.SystemBuffer;
            ULONG len = irpSp->Parameters.DeviceIoControl.InputBufferLength / sizeof(WCHAR);

            if (name != NULL && len > 0 && len <= MAX_PATH_LEN) {
                ExAcquireFastMutex(&g_Ctx.ListLock);
                if (g_Ctx.BlacklistCount < MAX_BLACKLIST_ENTRIES) {
                    RtlStringCbCopyW(g_Ctx.Blacklist[g_Ctx.BlacklistCount],
                                     MAX_PATH_LEN * sizeof(WCHAR), name);
                    g_Ctx.BlacklistCount++;
                }
                ExReleaseFastMutex(&g_Ctx.ListLock);
            }
        }
        break;

    case IOCTL_JF_CLEAR_LIST:
        ExAcquireFastMutex(&g_Ctx.ListLock);
        g_Ctx.BlacklistCount = 0;
        RtlZeroMemory(g_Ctx.Blacklist, sizeof(g_Ctx.Blacklist));
        ExReleaseFastMutex(&g_Ctx.ListLock);
        break;

    default:
        status = STATUS_INVALID_DEVICE_REQUEST;
        break;
    }

    Irp->IoStatus.Status = status;
    Irp->IoStatus.Information = info;
    IoCompleteRequest(Irp, IO_NO_INCREMENT);
    return status;
}

// ------------------------------------------------------------
// 驱动入口 — DriverEntry
// ------------------------------------------------------------
NTSTATUS DriverEntry(
    _In_ PDRIVER_OBJECT DriverObject,
    _In_ PUNICODE_STRING RegistryPath)
{
    UNREFERENCED_PARAMETER(RegistryPath);

    NTSTATUS status;
    PDEVICE_OBJECT deviceObject = NULL;
    UNICODE_STRING deviceName, symLink;

    DbgPrint("[JFstgrabDrv] 驱动加载中...\n");

    RtlInitUnicodeString(&deviceName, DEVICE_NAME);
    RtlInitUnicodeString(&symLink, SYMLINK_NAME);

    // 1. 创建设备对象
    status = IoCreateDevice(DriverObject, 0, &deviceName,
                            FILE_DEVICE_UNKNOWN, 0, FALSE, &deviceObject);
    if (!NT_SUCCESS(status)) {
        DbgPrint("[JFstgrabDrv] IoCreateDevice 失败: 0x%X\n", status);
        return status;
    }

    deviceObject->Flags |= DO_BUFFERED_IO;
    deviceObject->Flags &= ~DO_DEVICE_INITIALIZING;

    // 2. 创建符号链接（用户态通过 CreateFile("\\.\JFstgrabDrv") 访问）
    status = IoCreateSymbolicLink(&symLink, &deviceName);
    if (!NT_SUCCESS(status)) {
        IoDeleteDevice(deviceObject);
        return status;
    }

    // 3. 设置派遣函数
    for (ULONG i = 0; i < IRP_MJ_MAXIMUM_FUNCTION; i++) {
        DriverObject->MajorFunction[i] = IofCompleteRequest; // 默认完成
    }
    DriverObject->MajorFunction[IRP_MJ_DEVICE_CONTROL] = DeviceIoControlHandler;
    DriverObject->DriverUnload = DriverUnload; // 必须在卸载前取消注册回调

    // 4. 初始化全局状态
    ExInitializeFastMutex(&g_Ctx.ListLock);
    g_Ctx.DeviceObject = deviceObject;
    g_Ctx.EnableBlocking = TRUE;
    g_Ctx.IsWhitelistMode = FALSE;  // 默认黑名单模式
    g_Ctx.Initialized = TRUE;

    // 5. 注册进程创建回调 — 核心功能
    status = PsSetCreateProcessNotifyRoutine(ProcessNotifyCallback, FALSE);
    if (!NT_SUCCESS(status)) {
        DbgPrint("[JFstgrabDrv] 注册进程回调失败: 0x%X\n", status);
        IoDeleteSymbolicLink(&symLink);
        IoDeleteDevice(deviceObject);
        return status;
    }

    DbgPrint("[JFstgrabDrv] 驱动加载成功！回调已注册。\n");
    return STATUS_SUCCESS;
}

// ------------------------------------------------------------
// 驱动卸载 — DriverUnload
// ------------------------------------------------------------
VOID DriverUnload(_In_ PDRIVER_OBJECT DriverObject)
{
    UNREFERENCED_PARAMETER(DriverObject);

    DbgPrint("[JFstgrabDrv] 驱动卸载中...\n");

    // 1. 取消注册进程回调（重要：必须先做，否则卸载后回调指针悬空导致蓝屏）
    PsSetCreateProcessNotifyRoutine(ProcessNotifyCallback, TRUE);

    // 2. 删除符号链接和设备
    UNICODE_STRING symLink;
    RtlInitUnicodeString(&symLink, SYMLINK_NAME);
    IoDeleteSymbolicLink(&symLink);
    IoDeleteDevice(g_Ctx.DeviceObject);

    g_Ctx.Initialized = FALSE;

    DbgPrint("[JFstgrabDrv] 驱动已卸载。\n");
}
*/
