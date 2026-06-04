import React, { useMemo, useRef, useEffect } from 'react';
import { Card, Tag, Space, Typography, Tooltip, Empty, List } from 'antd';
import {
  AlertOutlined,
  WarningOutlined,
  InfoCircleOutlined,
  StopOutlined,
  ClockCircleOutlined,
} from '@ant-design/icons';

const { Text, Paragraph } = Typography;

interface Props {
  alerts: any[];
  style?: React.CSSProperties;
}

const severityConfig = {
  critical: { color: 'red', icon: <StopOutlined />, label: '严重' },
  warning: { color: 'orange', icon: <WarningOutlined />, label: '警告' },
  info: { color: 'blue', icon: <InfoCircleOutlined />, label: '信息' },
};

const behaviorTypeLabels: Record<string, string> = {
  process_launch: '进程启动',
  service_attack: '服务攻击',
  network_change: '网络变更',
  system_tool: '系统工具',
  other: '其他',
};

const AlertPanel: React.FC<Props> = ({ alerts, style }) => {
  const listRef = useRef<HTMLDivElement>(null);

  // 自动滚动到最新告警
  useEffect(() => {
    if (listRef.current) {
      listRef.current.scrollTop = 0;
    }
  }, [alerts.length]);

  // 格式化为相对时间
  const formatTime = (timestamp: string): string => {
    const diff = Math.round((Date.now() - new Date(timestamp).getTime()) / 1000);
    if (diff < 60) return `${diff}秒前`;
    if (diff < 3600) return `${Math.round(diff / 60)}分钟前`;
    return `${Math.round(diff / 3600)}小时前`;
  };

  return (
    <Card
      title={
        <Space>
          <AlertOutlined />
          <span>实时告警</span>
          {alerts.length > 0 && (
            <Tag color="red" style={{ marginLeft: 8 }}>
              共 {alerts.length} 条
            </Tag>
          )}
        </Space>
      }
      size="small"
      style={{ ...style, background: '#fff', borderRadius: 8 }}
      bodyStyle={{ padding: 0 }}
    >
      <div
        ref={listRef}
        style={{ maxHeight: 300, overflow: 'auto', padding: '0 12px' }}
      >
        {alerts.length === 0 ? (
          <Empty
            image={Empty.PRESENTED_IMAGE_SIMPLE}
            description="暂无告警记录"
            style={{ padding: '20px 0' }}
          />
        ) : (
          <List
            dataSource={alerts.slice(0, 100)}
            renderItem={(alert) => {
              const config = severityConfig[alert.severity as keyof typeof severityConfig] || severityConfig.info;
              return (
                <List.Item
                  style={{
                    padding: '8px 4px',
                    borderBottom: '1px solid #f0f0f0',
                    transition: 'background 0.3s',
                  }}
                >
                  <div style={{ width: '100%' }}>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 4 }}>
                      <Space size={4}>
                        <Tag color={config.color} icon={config.icon}>
                          {config.label}
                        </Tag>
                        <Tag>{behaviorTypeLabels[alert.behaviorType] || alert.behaviorType}</Tag>
                        <Text strong style={{ fontSize: 13 }}>
                          {alert.machineName}
                        </Text>
                      </Space>
                      <Space size={4}>
                        <Text type="secondary" style={{ fontSize: 11 }}>
                          <ClockCircleOutlined /> {formatTime(alert.timestamp)}
                        </Text>
                        <code style={{ fontSize: 11 }}>{alert.ipAddress}</code>
                      </Space>
                    </div>
                    <Tooltip title={alert.detail || alert.behavior}>
                      <Text style={{ fontSize: 12, color: '#333' }}>
                        {alert.behavior}
                      </Text>
                    </Tooltip>
                    {alert.detail && (
                      <Paragraph
                        type="secondary"
                        style={{ fontSize: 11, marginBottom: 0, marginTop: 2 }}
                        ellipsis={{ rows: 1 }}
                      >
                        {alert.detail}
                      </Paragraph>
                    )}
                  </div>
                </List.Item>
              );
            }}
          />
        )}
      </div>
    </Card>
  );
};

export default React.memo(AlertPanel);
