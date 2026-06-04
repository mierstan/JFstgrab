import { app, BrowserWindow, ipcMain, Tray, Menu, nativeImage } from 'electron';
import * as path from 'path';
import { WebSocketServerManager } from './websocket-server';
import { Database } from './database';

// 禁止多实例
const gotLock = app.requestSingleInstanceLock();
if (!gotLock) {
  app.quit();
  process.exit(0);
}

let mainWindow: BrowserWindow | null = null;
let tray: Tray | null = null;
let wsManager: WebSocketServerManager;
let db: Database;

// 教师端默认端口
const WS_PORT = 9452;

function createMainWindow(): void {
  mainWindow = new BrowserWindow({
    width: 1400,
    height: 900,
    minWidth: 1100,
    minHeight: 700,
    title: 'JFstgrab 机房智能管理系统 — 教师端',
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
    },
    show: false, // 等 ready-to-show 再显示，避免白屏
  });

  // 开发模式从 Vite 热加载，生产模式从打包文件加载
  const isDev = !app.isPackaged;
  if (isDev) {
    mainWindow.loadURL('http://localhost:5173');
    mainWindow.webContents.openDevTools();
  } else {
    mainWindow.loadFile(path.join(__dirname, '../renderer/index.html'));
  }

  mainWindow.once('ready-to-show', () => {
    mainWindow?.show();
  });

  mainWindow.on('closed', () => {
    mainWindow = null;
  });
}

function createTray(): void {
  // 创建托盘图标（使用 Electron 默认图标作为占位）
  const icon = nativeImage.createEmpty();
  tray = new Tray(icon);
  tray.setToolTip('JFstgrab 教师端 — 运行中');

  const contextMenu = Menu.buildFromTemplate([
    { label: '显示主窗口', click: () => mainWindow?.show() },
    { label: '服务器状态', enabled: false },
    { type: 'separator' },
    {
      label: '退出',
      click: () => {
        (app as any).isQuitting = true;
        app.quit();
      },
    },
  ]);
  tray.setContextMenu(contextMenu);

  tray.on('double-click', () => mainWindow?.show());
}

// 应用启动
app.whenReady().then(async () => {
  // 初始化数据库（异步加载 WASM）
  db = new Database();
  await db.initialize();

  // 启动 WebSocket 服务器
  wsManager = new WebSocketServerManager(db, WS_PORT);
  wsManager.start();

  // 创建窗口
  createMainWindow();
  createTray();

  // 注册 IPC 处理
  registerIpcHandlers();

  app.on('activate', () => {
    if (mainWindow === null) createMainWindow();
  });
});

// 所有窗口关闭时不清除（macOS 行为，保持托盘运行）
app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') {
    // 不退出，保持在托盘运行
  }
});

// 应用退出前清理
app.on('before-quit', () => {
  wsManager?.stop();
  db?.close();
});

// === IPC 处理器（渲染进程 ↔ 主进程通信） ===

function registerIpcHandlers(): void {
  // 获取学生列表
  ipcMain.handle('get-students', () => {
    return wsManager.getStudentList();
  });

  // 获取分组列表
  ipcMain.handle('get-groups', () => {
    return db.getGroups();
  });

  // 更新分组
  ipcMain.handle('update-group', (_e, machineName: string, group: string) => {
    db.updateGroup(machineName, group);
    return true;
  });

  // 发送指令到学生端
  ipcMain.handle('send-command', (_e, command: any) => {
    wsManager.sendCommand(command);
    db.logCommand(command);
    return true;
  });

  // 获取告警列表
  ipcMain.handle('get-alerts', (_e, limit: number) => {
    return db.getAlerts(limit);
  });

  // 获取操作日志
  ipcMain.handle('get-logs', (_e, limit: number) => {
    return db.getLogs(limit);
  });

  // 获取统计数据
  ipcMain.handle('get-stats', () => {
    return {
      onlineCount: wsManager.getOnlineCount(),
      totalStudents: wsManager.getStudentList().length,
      alertCountToday: db.getAlertCountToday(),
    };
  });

  // WebSocket 服务器状态更新 → 推送到渲染进程
  wsManager.onStudentUpdate = (students) => {
    mainWindow?.webContents.send('student-update', students);
  };

  wsManager.onAlertReceived = (alert) => {
    db.logAlert(alert);
    mainWindow?.webContents.send('alert-received', alert);
  };

  wsManager.onStatusUpdate = (status) => {
    mainWindow?.webContents.send('status-update', status);
  };
}

