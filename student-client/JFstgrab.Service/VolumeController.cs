using NAudio.CoreAudioApi;

namespace JFstgrab.Service;

/// <summary>
/// 音量控制器 — 通过 NAudio (Core Audio API) 控制系统主音量
/// 支持守护模式：后台持续强制执行设定的音量和静音状态，学生无法手动改回
/// </summary>
public class VolumeController : IDisposable
{
    private float _maxVolume = 1.0f;
    private float _targetVolume = 0.5f;
    private bool _targetMuted;
    private bool _guardRunning;
    private CancellationTokenSource? _guardCts;
    private Task? _guardTask;
    private bool _disposed;

    // 守护检查间隔（毫秒），越短越难被学生突破
    private const int GuardIntervalMs = 500;

    /// <summary>获取默认音频输出设备的 AudioEndpointVolume</summary>
    private static AudioEndpointVolume? GetEndpoint()
    {
        try
        {
            var enumerator = new MMDeviceEnumerator();
            var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return device.AudioEndpointVolume;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Volume] 获取音频设备失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 启动音量守护 — 后台定时强制拉回音量和静音，
    /// 即使用户手动拖动音量条或点取消静音，也会在 500ms 内被拉回
    /// </summary>
    public void StartGuard()
    {
        if (_guardRunning) return;
        _guardRunning = true;
        _guardCts = new CancellationTokenSource();
        _guardTask = Task.Run(() => GuardLoop(_guardCts.Token));
        Console.WriteLine("[Volume] 音量守护已启动（每 500ms 强制执行一次）");
    }

    /// <summary>停止音量守护</summary>
    public void StopGuard()
    {
        _guardRunning = false;
        try { _guardCts?.Cancel(); } catch { }
        _guardTask = null;
        _guardCts?.Dispose();
        _guardCts = null;
        Console.WriteLine("[Volume] 音量守护已停止");
    }

    /// <summary>后台守护循环：持续对比目标值和实际值，偏差即拉回</summary>
    private async Task GuardLoop(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            try
            {
                var ep = GetEndpoint();
                if (ep != null)
                {
                    // 强制拉回音量
                    var actualVol = ep.MasterVolumeLevelScalar;
                    var target = Math.Min(_targetVolume, _maxVolume);
                    if (Math.Abs(actualVol - target) > 0.005f)
                    {
                        ep.MasterVolumeLevelScalar = target;
                    }

                    // 强制拉回静音状态
                    if (_targetMuted && !ep.Mute)
                    {
                        ep.Mute = true;
                    }
                    else if (!_targetMuted && ep.Mute)
                    {
                        ep.Mute = false;
                    }
                }
            }
            catch { /* 静默重试 */ }

            try { await Task.Delay(GuardIntervalMs, cancel); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>设置最大音量上限，超出自动拉回</summary>
    public void ApplyMaxVolume(float maxLevel)
    {
        _maxVolume = Math.Clamp(maxLevel, 0f, 1f);
        // 如果当前目标音量超出限制，拉回
        if (_targetVolume > _maxVolume)
            _targetVolume = _maxVolume;
        ApplyNow();
    }

    /// <summary>设置目标音量 (0.0 - 1.0)，同时启动守护保持</summary>
    public void SetVolume(float level)
    {
        _targetVolume = Math.Clamp(level, 0f, _maxVolume);
        ApplyNow();
    }

    /// <summary>获取当前实际音量（唯一一次读取真实值）</summary>
    public float GetCurrentVolume()
    {
        var ep = GetEndpoint();
        if (ep == null) return _targetVolume;
        try { return ep.MasterVolumeLevelScalar; }
        catch { return _targetVolume; }
    }

    /// <summary>设置目标静音状态，守护会持续强制执行</summary>
    public void SetMute(bool mute)
    {
        _targetMuted = mute;
        ApplyNow();
    }

    /// <summary>查询当前静音状态</summary>
    public bool IsMuted()
    {
        var ep = GetEndpoint();
        if (ep == null) return _targetMuted;
        try { return ep.Mute; }
        catch { return _targetMuted; }
    }

    /// <summary>立即应用当前目标值（不依赖守护）</summary>
    private void ApplyNow()
    {
        var ep = GetEndpoint();
        if (ep == null) return;
        try
        {
            var target = Math.Min(_targetVolume, _maxVolume);
            ep.MasterVolumeLevelScalar = target;
            ep.Mute = _targetMuted;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Volume] ApplyNow 失败: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopGuard();
    }
}
