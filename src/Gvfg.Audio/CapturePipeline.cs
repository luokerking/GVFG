using Gvfg.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Gvfg.Audio;

internal sealed class CaptureFaultedEventArgs : EventArgs
{
    public CaptureFaultedEventArgs(string message, Exception? exception)
    {
        Message = message;
        Exception = exception;
    }

    public string Message { get; }

    public Exception? Exception { get; }
}

/// <summary>
/// Owns one WASAPI capture (microphone or playback loopback) and exposes it as a
/// continuous 48 kHz stereo float sample source. Underruns read as silence.
/// </summary>
internal sealed class CapturePipeline : ISampleProvider, IDisposable
{
    private readonly MMDevice _device;
    private readonly IWaveIn _capture;
    private readonly BufferedWaveProvider _buffer;
    private readonly ISampleProvider _pipeline;
    private int _stopping;
    private int _disposed;
    private int _running;

    public CapturePipeline(MMDevice device, bool loopback)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));

        try
        {
            _capture = loopback ? new WasapiLoopbackCapture(device) : new WasapiCapture(device);

            WaveFormat standardFormat = WaveFormatHelpers.ToStandardFormat(_capture.WaveFormat);
            _buffer = new BufferedWaveProvider(standardFormat)
            {
                BufferDuration = TimeSpan.FromSeconds(2),
                ReadFully = true,
                DiscardOnBufferOverflow = true,
            };

            ISampleProvider samples = _buffer.ToSampleProvider();
            if (samples.WaveFormat.SampleRate != AudioConstants.SampleRate)
            {
                samples = new WdlResamplingSampleProvider(samples, AudioConstants.SampleRate);
            }

            if (samples.WaveFormat.Channels != AudioConstants.Channels)
            {
                samples = new ChannelMapSampleProvider(samples);
            }

            _pipeline = samples;
            _capture.DataAvailable += OnDataAvailable;
            _capture.RecordingStopped += OnRecordingStopped;
        }
        catch
        {
            _capture?.Dispose();
            _device.Dispose();
            throw;
        }
    }

    public event EventHandler<CaptureFaultedEventArgs>? Faulted;

    public WaveFormat WaveFormat => _pipeline.WaveFormat;

    public string DeviceName
    {
        get
        {
            try
            {
                return _device.FriendlyName;
            }
            catch
            {
                return "音频设备";
            }
        }
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        Volatile.Write(ref _stopping, 0);
        _capture.StartRecording();
        Volatile.Write(ref _running, 1);
    }

    public void Stop()
    {
        Volatile.Write(ref _stopping, 1);
        if (Interlocked.Exchange(ref _running, 0) == 0)
        {
            return;
        }

        try
        {
            _capture.StopRecording();
        }
        catch
        {
            // The device may already have disappeared; disposal below still releases resources.
        }
    }

    public int Read(float[] buffer, int offset, int count) => _pipeline.Read(buffer, offset, count);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Stop();
        _capture.DataAvailable -= OnDataAvailable;
        _capture.RecordingStopped -= OnRecordingStopped;
        try
        {
            _capture.Dispose();
        }
        finally
        {
            _device.Dispose();
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0 || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            _buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
        }
        catch (ObjectDisposedException)
        {
            // Racing with Stop/Dispose is expected and harmless.
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (Volatile.Read(ref _stopping) != 0 || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        string message = e.Exception is null
            ? "音频采集设备已停止工作，可能已被拔出或停用。"
            : $"音频采集中断：{e.Exception.Message}";
        Faulted?.Invoke(this, new CaptureFaultedEventArgs(message, e.Exception));
    }
}
