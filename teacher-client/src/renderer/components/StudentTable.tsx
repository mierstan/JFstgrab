import React, { useMemo } from 'react';
import { Table, Tag, Progress, Space, Tooltip, Badge, Select, Button } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import {
  CheckCircleOutlined,
  CloseCircleOutlined,
  WifiOutlined,
  SoundOutlined,
  SafetyOutlined,
} from '@ant-design/icons';
import { StudentInfo } from '../types';

interface Props {
  students: StudentInfo[];
  selectedKeys: string[];
  onSelectChange: (keys: string[]) => void;
  onUpdateGroup: (machineName: string, group: string) => void;
}

const StudentTable: React.FC<Props> = ({
  students,
  selectedKeys,
  onSelectChange,
  onUpdateGroup,
}) => {
  // 预定义分组选项
  const groupOptions = [
    { value: 'default', label: '默认组' },
    { value: 'group1', label: '第一组' },
    { value: 'group2', label: '第二组' },
    { value: 'group3', label: '第三组' },
    { value: 'group4', label: '第四组' },
  ];

  const columns: ColumnsType<StudentInfo> = useMemo(() => [
    {
      title: '状态',
      dataIndex: 'online',
      key: 'online',
      width: 70,
      render: (online: boolean) => (
        <Badge status={online ? 'success' : 'default'} text={online ? '在线' : '离线'} />
      ),
      sorter: (a, b) => (a.online === b.online ? 0 : a.online ? -1 : 1),
    },
    {
      title: '机器名',
      dataIndex: 'machineName',
      key: 'machineName',
      width: 140,
      sorter: (a, b) => a.machineName.localeCompare(b.machineName),
      ellipsis: { showTitle: false },
      render: (text: string) => <Tooltip title={text}>{text}</Tooltip>,
    },
    {
      title: 'IP 地址',
      dataIndex: 'ipAddress',
      key: 'ipAddress',
      width: 130,
      render: (ip: string) => <code>{ip}</code>,
    },
    {
      title: '分组',
      dataIndex: 'group',
      key: 'group',
      width: 110,
      render: (group: string, record) => (
        <Select
          value={group}
          size="small"
          style={{ width: 90 }}
          options={groupOptions}
          onChange={(val) => onUpdateGroup(record.machineName, val)}
        />
      ),
    },
    {
      title: '音量',
      dataIndex: 'volume',
      key: 'volume',
      width: 120,
      render: (vol: number, record) => (
        <Space>
          {record.muted ? (
            <Tooltip title="已静音">
              <SoundOutlined style={{ color: '#ff4d4f' }} />
            </Tooltip>
          ) : (
            <SoundOutlined />
          )}
          <Progress
            percent={Math.round(vol * 100)}
            size="small"
            style={{ width: 60, margin: 0 }}
            showInfo={false}
          />
          <span>{Math.round(vol * 100)}%</span>
        </Space>
      ),
      sorter: (a, b) => a.volume - b.volume,
    },
    {
      title: '管控模式',
      dataIndex: 'appControlMode',
      key: 'appControlMode',
      width: 100,
      render: (mode: string) => (
        <Tag color={mode === 'whitelist' ? 'orange' : 'blue'}>
          {mode === 'whitelist' ? '白名单' : '黑名单'}
        </Tag>
      ),
    },
    {
      title: '网络',
      dataIndex: 'networkBlocked',
      key: 'networkBlocked',
      width: 80,
      render: (blocked: boolean) =>
        blocked ? (
          <Tooltip title="已断网">
            <WifiOutlined style={{ color: '#ff4d4f', fontSize: 18 }} />
          </Tooltip>
        ) : (
          <Tooltip title="正常">
            <WifiOutlined style={{ color: '#52c41a', fontSize: 18 }} />
          </Tooltip>
        ),
    },
    {
      title: '最后心跳',
      dataIndex: 'lastHeartbeat',
      key: 'lastHeartbeat',
      width: 150,
      render: (ts: string) => {
        const date = new Date(ts);
        const diff = Math.round((Date.now() - date.getTime()) / 1000);
        return (
          <Tooltip title={date.toLocaleString('zh-CN')}>
            <span>{diff < 60 ? `${diff}秒前` : `${Math.round(diff / 60)}分钟前`}</span>
          </Tooltip>
        );
      },
    },
  ], []);

  return (
    <div style={{ background: '#fff', borderRadius: 8, padding: 16 }}>
      <div style={{ marginBottom: 12, display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
        <span style={{ fontSize: 16, fontWeight: 600 }}>学生机列表</span>
        <Space>
          <Button size="small" onClick={() => {
            if (selectedKeys.length > 0) onSelectChange([]);
            else onSelectChange(students.filter(s => s.online).map(s => s.machineName));
          }}>
            {selectedKeys.length > 0 ? '取消全选' : '全选在线'}
          </Button>
          <span style={{ color: '#888', fontSize: 13 }}>
            已选 {selectedKeys.length} 台
          </span>
        </Space>
      </div>

      <Table
        dataSource={students}
        columns={columns}
        rowKey="machineName"
        size="small"
        rowSelection={{
          selectedRowKeys: selectedKeys,
          onChange: (keys) => onSelectChange(keys as string[]),
        }}
        pagination={{
          pageSize: 50,
          showSizeChanger: true,
          showTotal: (total, range) => `${range[0]}-${range[1]} / 共 ${total} 台`,
        }}
        scroll={{ y: 500 }}
        rowClassName={(record) => record.online ? '' : 'offline-row'}
      />
    </div>
  );
};

export default React.memo(StudentTable);
