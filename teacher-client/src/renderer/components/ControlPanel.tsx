import React, { useState } from 'react';
import {
  Card,
  Slider,
  Switch,
  Button,
  Space,
  Divider,
  Input,
  Select,
  Modal,
  message,
  Tooltip,
  Typography,
  Row,
  Col,
} from 'antd';
import {
  AudioOutlined,
  AudioMutedOutlined,
  LockOutlined,
  ReloadOutlined,
  PoweroffOutlined,
  WifiOutlined,
  GlobalOutlined,
  AppstoreOutlined,
  CodeOutlined,
  WarningOutlined,
} from '@ant-design/icons';

const { Text, Title } = Typography;
const { TextArea } = Input;

interface Props {
  selectedKeys: string[];
  sendCommand: (type: string, params: any, targets?: string[]) => void;
  selectAll: () => void;
  studentCount: number;
  selectedCount: number;
}

const ControlPanel: React.FC<Props> = ({
  selectedKeys,
  sendCommand,
  selectAll,
  studentCount,
  selectedCount,
}) => {
  const [volume, setVolume] = useState(50);
  const [muted, setMuted] = useState(false);
  const [maxVolume, setMaxVolume] = useState(80);
  const [appControlMode, setAppControlMode] = useState<'blacklist' | 'whitelist'>('blacklist');
  const [blacklistText, setBlacklistText] = useState('');
  const [websiteFilterMode, setWebsiteFilterMode] = useState<'blacklist' | 'whitelist'>('blacklist');
  const [websiteUrls, setWebsiteUrls] = useState('');

  // 快捷发送指令的通用包装
  const cmd = (type: string, params: any = {}) => sendCommand(type, params, selectedKeys);

  // === 音量控制 ===
  const handleSetVolume = () => {
    cmd('set_volume', { level: volume / 100, max_level: maxVolume / 100 });
    message.success(`音量已设置为 ${volume}%`);
  };

  const handleMuteToggle = () => {
    const newMuted = !muted;
    setMuted(newMuted);
    cmd('mute', { mute: newMuted });
    message.success(newMuted ? '已全体静音' : '已取消静音');
  };

  // === 程序管控 ===
  const handleSetAppMode = () => {
    const newMode = appControlMode === 'blacklist' ? 'whitelist' : 'blacklist';
    setAppControlMode(newMode);
    cmd('set_app_control_mode', { mode: newMode });
    message.success(`已切换为${newMode === 'blacklist' ? '黑名单' : '白名单'}模式`);
  };

  const handleUpdateBlacklist = () => {
    const entries = blacklistText.split('\n').filter(l => l.trim());
    cmd('update_app_blacklist', { entries });
    message.success(`黑名单已下发 (${entries.length} 项)`);
  };

  const handleUpdateWhitelist = () => {
    const entries = blacklistText.split('\n').filter(l => l.trim());
    cmd('update_app_whitelist', { entries });
    message.success(`白名单已下发 (${entries.length} 项)`);
  };

  // === 网络控制 ===
  const handleBlockNetwork = () => {
    Modal.confirm({
      title: '确认断网操作',
      content: `将对 ${selectedCount} 台选中的机器执行断网操作，确认继续？`,
      okText: '确认断网',
      okType: 'danger',
      cancelText: '取消',
      onOk: () => {
        cmd('block_network');
        message.success('已发送断网指令');
      },
    });
  };

  const handleRestoreNetwork = () => {
    cmd('restore_network');
    message.success('已发送恢复网络指令');
  };

  // === 网站过滤 ===
  const handleUpdateWebsiteFilter = () => {
    const urls = websiteUrls.split('\n').filter(l => l.trim());
    cmd('update_website_filter', { mode: websiteFilterMode, urls });
    message.success(`网站过滤已下发 (${urls.length} 个域名)`);
  };

  // === 远程命令 ===
  const handleLockScreen = () => cmd('lock_screen');
  const handleRestart = () => {
    Modal.confirm({
      title: '确认重启',
      content: `将对 ${selectedCount} 台选中的机器执行重启，确认继续？`,
      okText: '确认重启',
      okType: 'danger',
      onOk: () => cmd('restart'),
    });
  };
  const handleShutdown = () => {
    Modal.confirm({
      title: '确认关机',
      content: `将对 ${selectedCount} 台选中的机器执行关机，确认继续？`,
      okText: '确认关机',
      okType: 'danger',
      onOk: () => cmd('shutdown'),
    });
  };

  // === 自定义命令 ===
  const [customCmd, setCustomCmd] = useState('');
  const handleCustomCmd = () => {
    if (!customCmd.trim()) return;
    cmd('custom_command', { command: 'cmd.exe', args: `/c ${customCmd}`, timeout_sec: 30 });
    message.success('自定义命令已发送');
  };

  // 未选中学生时的警告
  const needSelect = selectedCount === 0;

  return (
    <div style={{ padding: '12px 16px' }}>
      {/* 选中信息 */}
      <Card size="small" style={{ marginBottom: 8, background: '#f6f8fa' }}>
        <Space>
          <Text strong>已选中:</Text>
          <Text style={{ color: '#1677ff' }}>{selectedCount} 台</Text>
          <Text type="secondary">/ 在线 {studentCount} 台</Text>
          <Button size="small" type="link" onClick={selectAll}>全选/取消</Button>
        </Space>
      </Card>

      {/* ========== 音量控制 ========== */}
      <Card size="small" title={<><AudioOutlined /> 音量控制</>} style={{ marginBottom: 8 }}>
        <div style={{ marginBottom: 8 }}>
          <Text type="secondary" style={{ fontSize: 12 }}>当前音量</Text>
          <Slider
            value={volume}
            onChange={setVolume}
            min={0} max={100}
            marks={{ 0: '0', 25: '25', 50: '50', 75: '75', 100: '100' }}
          />
        </div>
        <div style={{ marginBottom: 8 }}>
          <Text type="secondary" style={{ fontSize: 12 }}>最大音量限制</Text>
          <Slider value={maxVolume} onChange={setMaxVolume} min={0} max={100} />
        </div>
        <Row gutter={8}>
          <Col span={12}>
            <Button block onClick={handleSetVolume} disabled={needSelect}
              icon={<AudioOutlined />}>应用音量</Button>
          </Col>
          <Col span={12}>
            <Button block onClick={handleMuteToggle} disabled={needSelect}
              icon={muted ? <AudioMutedOutlined /> : <AudioOutlined />}
              danger={muted}>
              {muted ? '取消静音' : '一键静音'}
            </Button>
          </Col>
        </Row>
      </Card>

      {/* ========== 程序管控 ========== */}
      <Card size="small" title={<><AppstoreOutlined /> 程序管控</>} style={{ marginBottom: 8 }}>
        <Space style={{ marginBottom: 8, width: '100%', justifyContent: 'space-between' }}>
          <Space>
            <Text type="secondary">当前模式:</Text>
            <Tag color={appControlMode === 'blacklist' ? 'blue' : 'orange'}>
              {appControlMode === 'blacklist' ? '黑名单' : '白名单'}
            </Tag>
          </Space>
          <Button size="small" onClick={handleSetAppMode} disabled={needSelect}>
            切换模式
          </Button>
        </Space>
        <TextArea
          value={blacklistText}
          onChange={e => setBlacklistText(e.target.value)}
          placeholder={'每行一个进程名或路径，例如:\nnotepad.exe\nC:\\Program Files\\game\\game.exe'}
          rows={4}
          style={{ marginBottom: 8, fontFamily: 'Consolas, monospace', fontSize: 12 }}
        />
        <Row gutter={8}>
          <Col span={12}>
            <Button block size="small" onClick={handleUpdateBlacklist} disabled={needSelect}>
              更新黑名单
            </Button>
          </Col>
          <Col span={12}>
            <Button block size="small" onClick={handleUpdateWhitelist} disabled={needSelect}>
              更新白名单
            </Button>
          </Col>
        </Row>
      </Card>

      {/* ========== 网络控制 ========== */}
      <Card size="small" title={<><WifiOutlined /> 网络控制</>} style={{ marginBottom: 8 }}>
        <Button
          block danger
          icon={<WifiOutlined />}
          onClick={handleBlockNetwork}
          disabled={needSelect}
          style={{ marginBottom: 8 }}>
          一键断网
        </Button>
        <Button
          block
          icon={<GlobalOutlined />}
          onClick={handleRestoreNetwork}
          disabled={needSelect}>
          恢复网络
        </Button>
      </Card>

      {/* ========== 网站过滤 ========== */}
      <Card size="small" title={<><GlobalOutlined /> 网站过滤</>} style={{ marginBottom: 8 }}>
        <Space style={{ marginBottom: 8 }}>
          <Text type="secondary">模式:</Text>
          <Select
            value={websiteFilterMode}
            onChange={setWebsiteFilterMode}
            size="small"
            style={{ width: 100 }}
            options={[
              { value: 'blacklist', label: '黑名单' },
              { value: 'whitelist', label: '白名单' },
            ]}
          />
        </Space>
        <TextArea
          value={websiteUrls}
          onChange={e => setWebsiteUrls(e.target.value)}
          placeholder={'每行一个域名，例如:\nexample.com\ngame.com'}
          rows={4}
          style={{ marginBottom: 8, fontFamily: 'Consolas, monospace', fontSize: 12 }}
        />
        <Button block size="small" onClick={handleUpdateWebsiteFilter} disabled={needSelect}>
          下发网站过滤
        </Button>
      </Card>

      {/* ========== 远程命令 ========== */}
      <Card size="small" title={<><WarningOutlined /> 远程命令</>} style={{ marginBottom: 8 }}>
        <Row gutter={8} style={{ marginBottom: 8 }}>
          <Col span={8}>
            <Tooltip title="锁屏 (Win+L)">
              <Button block icon={<LockOutlined />} onClick={handleLockScreen} disabled={needSelect}>
                锁屏
              </Button>
            </Tooltip>
          </Col>
          <Col span={8}>
            <Tooltip title="远程重启">
              <Button block icon={<ReloadOutlined />} onClick={handleRestart}
                disabled={needSelect} danger>
                重启
              </Button>
            </Tooltip>
          </Col>
          <Col span={8}>
            <Tooltip title="远程关机">
              <Button block icon={<PoweroffOutlined />} onClick={handleShutdown}
                disabled={needSelect} danger>
                关机
              </Button>
            </Tooltip>
          </Col>
        </Row>

        {/* 自定义命令 */}
        <Text type="secondary" style={{ fontSize: 12 }}>自定义命令（将作为 cmd 参数执行）</Text>
        <Input
          value={customCmd}
          onChange={e => setCustomCmd(e.target.value)}
          placeholder='例如: tasklist | findstr chrome'
          size="small"
          style={{ marginBottom: 4 }}
          prefix={<CodeOutlined />}
        />
        <Button block size="small" onClick={handleCustomCmd} disabled={needSelect}>
          发送自定义命令
        </Button>
      </Card>
    </div>
  );
};

// Tag 组件引用
const Tag = ({ color, children }: { color: string; children: React.ReactNode }) => (
  <span style={{
    display: 'inline-block',
    padding: '0 8px',
    borderRadius: 4,
    fontSize: 12,
    color: color === 'blue' ? '#1677ff' : color === 'orange' ? '#fa8c16' : '#666',
    background: color === 'blue' ? '#e6f4ff' : color === 'orange' ? '#fff7e6' : '#f5f5f5',
    border: `1px solid ${color === 'blue' ? '#1677ff' : color === 'orange' ? '#fa8c16' : '#d9d9d9'}20`,
  }}>{children}</span>
);

export default React.memo(ControlPanel);
