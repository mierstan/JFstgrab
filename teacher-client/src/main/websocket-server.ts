import { WebSocketServer, WebSocket } from 'ws';
import { v4 as uuidv4 } from 'uuid';
import * as http from 'http';
import { Database } from './database';

// ============================================================
// 学生端连接信息
// ============================================================
interface StudentConnection {
  ws: WebSocket;
  machineName: string;
  ipAddress: string;
  osVersion: string;
  group: string;
  connectedAt: string;
  lastHeartbeat: string;
  status: StudentStatus;
}

interface StudentStatus {
  volume: number;
  muted: boolean;
  appControlMode: 'blacklist' | 'whitelist';
  runningProcesses: string[];
  networkBlocked: boolean;
  websiteFilterEnabled: boolean;
  online: boolean;
}

// ============================================================
// JSON 指令协议类型
// ============================================================
export interface JFCommand {
  type: string;
  id: string;
  timestamp: string;
  target: string[];
  params: any;
  source: string;
}

export interface StudentInfo {
  machineName: string;
  ipAddress: string;
  osVersion: string;
  group: string;
  connectedAt: string;
  lastHeartbeat: string;
  online: boolean;
  volume: number;
  muted: boolean;
  appControlMode: string;
  networkBlocked: boolean;
}

export interface RiskAlert {
  machineName: string;
  ipAddress: string;
  behavior: string;
  behaviorType: string;
  detail: string;
  severity: string;
  timestamp: string;
  screenshotData?: string;
}

// ============================================================
// WebSocket 服务端管理器
// ============================================================
export class WebSocketServerManager {
  private wss: WebSocketServer | null = null;
  private students: Map<string, StudentConnection> = new Map();
  private db: Database;
  private port: number;
  private heartbeatTimer: NodeJS.Timeout | null = null;

  // 回调函数
  onStudentUpdate: ((students: StudentInfo[]) => void) | null = null;
  onAlertReceived: ((alert: RiskAlert) => void) | null = null;
  onStatusUpdate: ((status: any) => void) | null = null;

  constructor(db: Database, port: number) {
    this.db = db;
    this.port = port;
  }

  /** 启动 WebSocket 服务器 */
  start(): void {
    const server = http.createServer((_req, res) => {
      res.writeHead(200, { 'Content-Type': 'application/json' });
      res.end(JSON.stringify({ service: 'JFstgrab Teacher Server', status: 'running' }));
    });

    this.wss = new WebSocketServer({ server });

    this.wss.on('connection', (ws, req) => {
      const clientIp = req.socket.remoteAddress || 'unknown';
      let machineName = 'unknown';

      // 为每个连接生成临时标识
      const tempId = uuidv4();
      console.log(`[WS] 新连接: ${tempId} 来自 ${clientIp}`);

      // 初始化空的学生记录
      this.students.set(tempId, {
        ws,
        machineName: 'unknown',
        ipAddress: clientIp,
        osVersion: '',
        group: 'default',
        connectedAt: new Date().toISOString(),
        lastHeartbeat: new Date().toISOString(),
        status: {
          volume: 0.5,
          muted: false,
          appControlMode: 'blacklist',
          runningProcesses: [],
          networkBlocked: false,
          websiteFilterEnabled: false,
          online: true,
        },
      });

      // 消息处理
      ws.on('message', (data: Buffer) => {
        try {
          const msg: JFCommand = JSON.parse(data.toString());
          this.handleMessage(tempId, ws, msg);
        } catch (e) {
          console.error('[WS] 消息解析失败:', e);
        }
      });

      // 断开处理
      ws.on('close', () => {
        const student = this.students.get(tempId);
        if (student) {
          student.status.online = false;
          console.log(`[WS] 断开连接: ${student.machineName} (${clientIp})`);
          this.notifyStudentUpdate();
        }
        // 延迟移除（保留离线记录一段时间）
        setTimeout(() => {
          this.students.delete(tempId);
          this.notifyStudentUpdate();
        }, 30000);
      });

      ws.on('error', (err) => {
        console.error(`[WS] 连接错误 (${tempId}):`, err.message);
      });
    });

    // 心跳检查：每10秒检查所有连接
    this.heartbeatTimer = setInterval(() => this.checkHeartbeats(), 10000);

    server.listen(this.port, () => {
      console.log(`[WS] JFstgrab 教师端服务器启动在端口 ${this.port}`);
    });
  }

  /** 处理收到的消息 */
  private handleMessage(tempId: string, ws: WebSocket, msg: JFCommand): void {
    const student = this.students.get(tempId);
    if (!student) return;

    switch (msg.type) {
      case 'register': {
        // 学生端注册上线
        const params = msg.params || {};
        student.machineName = params.machine_name || msg.source || 'unknown';
        student.ipAddress = params.ip_address || student.ipAddress;
        student.osVersion = params.os_version || '';
        student.group = params.group || 'default';
        student.lastHeartbeat = new Date().toISOString();
        student.status.online = true;

        // 使用机器名作为 key（替换 tempId）
        this.students.delete(tempId);
        this.students.set(student.machineName, student);

        // 将机器名存入数据库
        this.db.upsertStudent({
          machineName: student.machineName,
          ipAddress: student.ipAddress,
          osVersion: student.osVersion,
          group: student.group,
        });

        console.log(`[WS] 注册: ${student.machineName} (${student.ipAddress})`);

        // 回复注册确认
        this.sendTo(ws, {
          type: 'register_ack',
          id: msg.id,
          source: 'teacher',
          timestamp: new Date().toISOString(),
          target: [student.machineName],
          params: { accepted: true, assigned_group: student.group, server_time: new Date().toISOString() },
        });

        this.notifyStudentUpdate();
        break;
      }

      case 'heartbeat': {
        student.lastHeartbeat = new Date().toISOString();
        student.status.online = true;
        break;
      }

      case 'status_report': {
        const params = msg.params || {};
        student.status = {
          volume: params.volume ?? student.status.volume,
          muted: params.muted ?? student.status.muted,
          appControlMode: params.app_control_mode ?? student.status.appControlMode,
          runningProcesses: params.running_processes ?? student.status.runningProcesses,
          networkBlocked: params.network_blocked ?? student.status.networkBlocked,
          websiteFilterEnabled: params.website_filter_enabled ?? student.status.websiteFilterEnabled,
          online: true,
        };
        student.lastHeartbeat = new Date().toISOString();
        this.notifyStudentUpdate();
        break;
      }

      case 'risk_alert': {
        const alert: RiskAlert = {
          machineName: msg.params?.machine_name || student.machineName,
          ipAddress: msg.params?.ip_address || student.ipAddress,
          behavior: msg.params?.behavior || '未知行为',
          behaviorType: msg.params?.behavior_type || 'unknown',
          detail: msg.params?.detail || '',
          severity: msg.params?.severity || 'info',
          timestamp: msg.params?.timestamp || new Date().toISOString(),
          screenshotData: msg.params?.screenshot_data,
        };

        console.log(`[ALERT] ${alert.machineName}: ${alert.behavior} [${alert.severity}]`);
        this.onAlertReceived?.(alert);
        break;
      }

      case 'ack': {
        const params = msg.params || {};
        console.log(`[ACK] ${student.machineName}: ${params.message || 'OK'}`);
        break;
      }

      default: {
        console.log(`[WS] 未知消息类型: ${msg.type} 来自 ${student.machineName}`);
      }
    }
  }

  /** 心跳检查：超过15秒未收到心跳标记离线 */
  private checkHeartbeats(): void {
    const now = Date.now();
    const timeout = 15000; // 15秒超时

    for (const [key, student] of this.students) {
      const lastHb = new Date(student.lastHeartbeat).getTime();
      if (now - lastHb > timeout) {
        student.status.online = false;
      }
    }
    this.notifyStudentUpdate();
  }

  /** 发送指令到学生端（支持单播、组播、广播） */
  sendCommand(command: JFCommand): void {
    const targets = command.target || [];
    const isBroadcast = targets.includes('all') || targets.includes('broadcast') || targets.length === 0;

    for (const [name, student] of this.students) {
      if (student.ws.readyState !== WebSocket.OPEN) continue;

      if (isBroadcast) {
        this.sendTo(student.ws, command);
      } else if (targets.includes(name)) {
        this.sendTo(student.ws, command);
      } else if (targets.includes(student.group)) {
        // 按分组发送
        this.sendTo(student.ws, command);
      }
    }
  }

  /** 发送 JSON 消息到指定连接 */
  private sendTo(ws: WebSocket, msg: any): void {
    if (ws.readyState !== WebSocket.OPEN) return;
    try {
      ws.send(JSON.stringify(msg));
    } catch (e) {
      console.error('[WS] 发送失败:', e);
    }
  }

  /** 获取学生列表快照 */
  getStudentList(): StudentInfo[] {
    const list: StudentInfo[] = [];
    for (const [name, s] of this.students) {
      list.push({
        machineName: s.machineName,
        ipAddress: s.ipAddress,
        osVersion: s.osVersion,
        group: s.group,
        connectedAt: s.connectedAt,
        lastHeartbeat: s.lastHeartbeat,
        online: s.status.online,
        volume: s.status.volume,
        muted: s.status.muted,
        appControlMode: s.status.appControlMode,
        networkBlocked: s.status.networkBlocked,
      });
    }
    return list;
  }

  /** 获取在线学生数 */
  getOnlineCount(): number {
    let count = 0;
    for (const s of this.students.values()) {
      if (s.status.online) count++;
    }
    return count;
  }

  /** 推送学生列表更新到渲染进程 */
  private notifyStudentUpdate(): void {
    this.onStudentUpdate?.(this.getStudentList());
  }

  /** 停止服务器 */
  stop(): void {
    if (this.heartbeatTimer) clearInterval(this.heartbeatTimer);
    this.wss?.close();
    console.log('[WS] 服务器已停止');
  }
}
