using NAudio.CoreAudioApi;

namespace KillGames;

/// <summary>通过 Windows Core Audio 把默认播放设备拉到最大音量，并在事后恢复原值。</summary>
internal sealed class VolumeBooster : IDisposable
{
    private readonly MMDevice? _device;
    private readonly AudioEndpointVolume? _volume;
    private float _originalVolume;
    private bool _originalMute;
    private bool _captured;

    public VolumeBooster()
    {
        using var enumerator = new MMDeviceEnumerator();
        _device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        _volume = _device.AudioEndpointVolume;
    }

    public void Maximize()
    {
        if (_volume == null)
        {
            return;
        }

        if (!_captured)
        {
            _originalVolume = _volume.MasterVolumeLevelScalar;
            _originalMute = _volume.Mute;
            _captured = true;
        }

        ForceMax();
    }

    /// <summary>保持最大音量（期间用户手动调低也会被拉回）。</summary>
    public void ForceMax()
    {
        if (_volume == null)
        {
            return;
        }

        try
        {
            if (_volume.Mute)
            {
                _volume.Mute = false;
            }
        }
        catch
        {
            // 某些驱动不支持取消静音，忽略，继续尝试调音量
        }

        try
        {
            if (_volume.MasterVolumeLevelScalar < 0.999f)
            {
                _volume.MasterVolumeLevelScalar = 1.0f;
            }
        }
        catch
        {
            // 忽略瞬时错误
        }
    }

    public void Restore()
    {
        if (_volume == null || !_captured)
        {
            return;
        }

        try
        {
            _volume.MasterVolumeLevelScalar = _originalVolume;
        }
        catch
        {
            // ignore
        }

        try
        {
            _volume.Mute = _originalMute;
        }
        catch
        {
            // ignore
        }

        _captured = false;
    }

    public void Dispose()
    {
        _device?.Dispose();
    }
}
