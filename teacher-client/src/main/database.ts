import * as path from 'path';
import * as fs from 'fs';
import { app } from 'electron';

/**
 * 教师端数据存储 — 基于 JSON 文件（零依赖，无需 WASM/原生模块）
 * 生产环境可替换为 SQLite
 */
export class Database {
  private dataPath: string;
  private data: {
    students: Record<string, any>;
    commands: any[];
    alerts: any[];
  };

  constructor() {
    this.dataPath = path.join(app.getPath('userData'), 'jfstgrab_teacher_data.json');
    this.data = { students: {}, commands: [], alerts: [] };
  }

  async initialize(): Promise<void> {
    try {
      if (fs.existsSync(this.dataPath)) {
        const raw = fs.readFileSync(this.dataPath, 'utf-8');
        const loaded = JSON.parse(raw);
        this.data.students = loaded.students || {};
        this.data.commands = loaded.commands || [];
        this.data.alerts = loaded.alerts || [];

        // 限制日志数量
        if (this.data.commands.length > 10000) this.data.commands = this.data.commands.slice(-5000);
        if (this.data.alerts.length > 5000) this.data.alerts = this.data.alerts.slice(-2500);
      }
    } catch {
      this.data = { students: {}, commands: [], alerts: [] };
    }
    console.log('[DB] 数据存储初始化完成:', this.dataPath);
  }

  private save(): void {
    try {
      const dir = path.dirname(this.dataPath);
      if (!fs.existsSync(dir)) fs.mkdirSync(dir, { recursive: true });
      fs.writeFileSync(this.dataPath, JSON.stringify(this.data, null, 2), 'utf-8');
    } catch (e) {
      console.error('[DB] 保存失败:', e);
    }
  }

  upsertStudent(s: { machineName: string; ipAddress: string; osVersion: string; group: string }): void {
    const existing = this.data.students[s.machineName];
    this.data.students[s.machineName] = {
      ...existing,
      machineName: s.machineName,
      ipAddress: s.ipAddress,
      osVersion: s.osVersion,
      groupName: existing?.groupName || s.group || 'default',
      lastSeen: new Date().toISOString(),
      firstSeen: existing?.firstSeen || new Date().toISOString(),
    };
    this.save();
  }

  updateGroup(machineName: string, group: string): void {
    if (this.data.students[machineName]) {
      this.data.students[machineName].groupName = group;
      this.save();
    }
  }

  getGroups(): { name: string; description: string }[] {
    const groups = new Set<string>();
    for (const s of Object.values(this.data.students)) {
      if ((s as any).groupName) groups.add((s as any).groupName);
    }
    return Array.from(groups).map(g => ({ name: g, description: '' }));
  }

  logCommand(cmd: { type: string; target?: string[]; params?: any }): void {
    this.data.commands.unshift({
      timestamp: new Date().toISOString(),
      commandType: cmd.type,
      targets: JSON.stringify(cmd.target || []),
      params: JSON.stringify(cmd.params || {}),
    });
    if (this.data.commands.length > 10000) this.data.commands = this.data.commands.slice(0, 5000);
    this.save();
  }

  logAlert(alert: {
    machineName: string; ipAddress: string; behavior: string;
    behaviorType: string; detail: string; severity: string; timestamp: string;
  }): void {
    this.data.alerts.unshift({
      ...alert,
      id: Date.now(),
      acknowledged: 0,
    });
    if (this.data.alerts.length > 5000) this.data.alerts = this.data.alerts.slice(0, 2500);
    this.save();
  }

  getAlerts(limit: number = 100): any[] {
    return this.data.alerts.slice(0, limit);
  }

  getLogs(limit: number = 200): any[] {
    return this.data.commands.slice(0, limit);
  }

  getAlertCountToday(): number {
    const today = new Date().toISOString().split('T')[0];
    return this.data.alerts.filter((a: any) => a.timestamp?.startsWith(today)).length;
  }

  close(): void {
    this.save();
  }
}
