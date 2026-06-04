/** 学生机信息 */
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

/** 风险告警 */
export interface RiskAlert {
  id: string;
  timestamp: string;
  machineName: string;
  ipAddress: string;
  behavior: string;
  behaviorType: string;
  detail: string;
  severity: 'info' | 'warning' | 'critical';
  acknowledged: boolean;
}

/** 操作日志 */
export interface CommandLog {
  id: number;
  timestamp: string;
  commandType: string;
  targets: string;
  params: string;
  operator: string;
}

/** 分组信息 */
export interface GroupInfo {
  name: string;
  description: string;
}
