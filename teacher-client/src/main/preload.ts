import { contextBridge, ipcRenderer } from 'electron';

/**
 * preload 脚本 — 暴露安全的 API 桥接到渲染进程
 * 遵循 contextIsolation 安全原则
 */
contextBridge.exposeInMainWorld('api', {
  // === 学生管理 ===
  getStudents: () => ipcRenderer.invoke('get-students'),
  getGroups: () => ipcRenderer.invoke('get-groups'),
  updateGroup: (machineName: string, group: string) =>
    ipcRenderer.invoke('update-group', machineName, group),

  // === 指令发送 ===
  sendCommand: (command: any) => ipcRenderer.invoke('send-command', command),

  // === 数据和日志 ===
  getAlerts: (limit?: number) => ipcRenderer.invoke('get-alerts', limit || 200),
  getLogs: (limit?: number) => ipcRenderer.invoke('get-logs', limit || 200),
  getStats: () => ipcRenderer.invoke('get-stats'),

  // === 事件监听 ===
  onStudentUpdate: (callback: (students: any[]) => void) => {
    ipcRenderer.on('student-update', (_e, students) => callback(students));
  },
  onAlertReceived: (callback: (alert: any) => void) => {
    ipcRenderer.on('alert-received', (_e, alert) => callback(alert));
  },
  onStatusUpdate: (callback: (status: any) => void) => {
    ipcRenderer.on('status-update', (_e, status) => callback(status));
  },

  // 移除监听器
  removeAllListeners: (channel: string) => {
    ipcRenderer.removeAllListeners(channel);
  },
});
