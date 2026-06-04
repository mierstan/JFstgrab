import React, { useEffect, useState, useCallback } from 'react';
import { ConfigProvider, Layout, theme, Typography, Space, Tag } from 'antd';
import {
  DesktopOutlined,
  AlertOutlined,
  SettingOutlined,
  ApiOutlined,
} from '@ant-design/icons';
import zhCN from 'antd/locale/zh_CN';
import dayjs from 'dayjs';
import 'dayjs/locale/zh-cn';
import StudentTable from './components/StudentTable';
import ControlPanel from './components/ControlPanel';
import AlertPanel from './components/AlertPanel';
import { StudentInfo } from './types';

dayjs.locale('zh-cn');

const { Header, Sider, Content } = Layout;
const { Text } = Typography;

// Electron API 类型声明
declare global {
  interface Window {
    api: {
      getStudents: () => Promise<StudentInfo[]>;
      getGroups: () => Promise<any[]>;
      getAlerts: (limit?: number) => Promise<any[]>;
      getLogs: (limit?: number) => Promise<any[]>;
      getStats: () => Promise<any>;
      sendCommand: (cmd: any) => Promise<boolean>;
      updateGroup: (name: string, group: string) => Promise<boolean>;
      onStudentUpdate: (cb: (students: StudentInfo[]) => void) => void;
      onAlertReceived: (cb: (alert: any) => void) => void;
      onStatusUpdate: (cb: (status: any) => void) => void;
      removeAllListeners: (channel: string) => void;
    };
  }
}

const App: React.FC = () => {
  const [students, setStudents] = useState<StudentInfo[]>([]);
  const [selectedKeys, setSelectedKeys] = useState<string[]>([]);
  const [alerts, setAlerts] = useState<any[]>([]);
  const [onlineCount, setOnlineCount] = useState(0);
  const [totalCount, setTotalCount] = useState(0);

  // 订阅学生列表更新
  useEffect(() => {
    window.api.onStudentUpdate((list: StudentInfo[]) => {
      setStudents(list);
      const online = list.filter(s => s.online).length;
      setOnlineCount(online);
      setTotalCount(list.length);
    });

    // 订阅实时告警
    window.api.onAlertReceived((alert: any) => {
      setAlerts(prev => [alert, ...prev].slice(0, 500));
    });

    // 初始加载告警
    window.api.getAlerts(200).then(setAlerts);
    window.api.getStats().then(stats => {
      setOnlineCount(stats.onlineCount);
      setTotalCount(stats.totalStudents);
    });

    return () => {
      window.api.removeAllListeners('student-update');
      window.api.removeAllListeners('alert-received');
    };
  }, []);

  // 发送指令
  const sendCommand = useCallback((type: string, params: any, targets?: string[]) => {
    const cmdTargets = targets || selectedKeys;
    if (cmdTargets.length === 0) {
      cmdTargets.push('all');
    }

    window.api.sendCommand({
      type,
      id: Date.now().toString(36),
      timestamp: new Date().toISOString(),
      target: cmdTargets,
      params,
      source: 'teacher',
    });
  }, [selectedKeys]);

  // 全选/取消全选
  const selectAll = useCallback(() => {
    const onlineNames = students.filter(s => s.online).map(s => s.machineName);
    if (selectedKeys.length === onlineNames.length) {
      setSelectedKeys([]);
    } else {
      setSelectedKeys(onlineNames);
    }
  }, [students, selectedKeys]);

  return (
    <ConfigProvider
      locale={zhCN}
      theme={{
        algorithm: theme.defaultAlgorithm,
        token: {
          colorPrimary: '#1677ff',
          borderRadius: 6,
          fontFamily: '-apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif',
        },
      }}
    >
      <Layout style={{ minHeight: '100vh' }}>
        {/* 顶部导航 */}
        <Header style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '0 24px',
          background: '#001529',
          height: 56,
        }}>
          <Space size="middle">
            <DesktopOutlined style={{ fontSize: 24, color: '#1677ff' }} />
            <Text strong style={{ color: '#fff', fontSize: 18 }}>
              JFstgrab 机房智能管理系统
            </Text>
          </Space>

          <Space size="large">
            <Tag icon={<ApiOutlined />} color="green">
              服务器运行中
            </Tag>
            <Tag color="blue">
              在线: {onlineCount}/{totalCount}
            </Tag>
            <Tag color={alerts.length > 0 ? 'red' : 'default'}>
              告警: {alerts.filter(a => new Date(a.timestamp).getTime() > Date.now() - 3600000).length}
            </Tag>
          </Space>
        </Header>

        <Layout>
          {/* 左侧控制面板 */}
          <Sider width={360} style={{ background: '#fff', borderRight: '1px solid #f0f0f0', overflow: 'auto' }}>
            <ControlPanel
              selectedKeys={selectedKeys}
              sendCommand={sendCommand}
              selectAll={selectAll}
              studentCount={students.filter(s => s.online).length}
              selectedCount={selectedKeys.filter(k =>
                students.some(s => s.machineName === k && s.online)
              ).length}
            />
          </Sider>

          {/* 右侧：学生列表 + 告警区 */}
          <Content style={{ padding: 16, overflow: 'auto' }}>
            <StudentTable
              students={students}
              selectedKeys={selectedKeys}
              onSelectChange={setSelectedKeys}
              onUpdateGroup={(name, group) => window.api.updateGroup(name, group)}
            />
            <AlertPanel alerts={alerts} style={{ marginTop: 16 }} />
          </Content>
        </Layout>
      </Layout>
    </ConfigProvider>
  );
};

export default App;
