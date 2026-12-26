using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Gvfg.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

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
/// Owns one NAudio 3.4 <see cref="WasapiRecorder"/> (microphone, whole-device loopback or
/// process-tree loopback) and exposes it as a continuous 48 kHz stereo float sample source.
/// Underruns read as silence.
/// </summary>
internal sealed class CapturePipeline : ISampleProvider, IDisposable
{
    private static readonly WaveFormat EngineFormat =
        WaveFormat.CreateIeeeFloatWaveFormat(AudioConstants.SampleRate, AudioConstants.Channels);

    private readonly WasapiRecorder _recorder;
    private readonly BufferedWaveProvider _buffer;
    private readonly MMDevice? _device;
    private readonly bool _isProcessLoopback;
    private int _stopping;
    private int _disposed;
    private int _running;

    private CapturePipeline(
        WasapiRecorder recorder,
        MMDevice? device,
        string deviceName,
        bool isProcessLoopback)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        WaveFormat format = recorder.WaveFormat;
        if (format.SampleRate != AudioConstants.SampleRate ||
            format.Channels != AudioConstants.Channels ||
            format.BitsPerSample != 32 ||
            format.Encoding is not (WaveFormatEncoding.IeeeFloat or WaveFormatEncoding.Extensible))
        {
            throw new AudioEngineException(
                $"音频采集格式不受支持：需要 48 kHz / 立体声 / 32-bit float，实际为 {format}。");
        }

        _recorder = recorder;
        _device = device;
        _isProcessLoopback = isProcessLoopback;
        DeviceName = deviceName;
        _buffer = new BufferedWaveProvider(EngineFormat, TimeSpan.FromSeconds(2))
        {
            ReadFully = true,
            DiscardOnBufferOverflow = true,
        };

        _recorder.DataAvailable += OnDataAvailable;
        _recorder.RecordingStopped += OnRecordingStopped;
    }

    public event EventHandler<CaptureFaultedEventArgs>? Faulted;

    public WaveFormat WaveFormat => EngineFormat;

    public string DeviceName { get; }

    public static CapturePipeline CreateMicrophone(MMDevice device) => CreateDevice(device, loopback: false);

    public static CapturePipeline CreateLoopback(MMDevice device) => CreateDevice(device, loopback: true);

    /// <summary>Captures the target process and all of its child processes (Windows 10 2004+).</summary>
    [SupportedOSPlatform("windows10.0.19041")]
    public static async Task<CapturePipeline> CreateProcessLoopbackAsync(uint processId, string displayName)
    {
        if (processId == 0)
        {
            throw new AudioEngineException("要捕获的应用进程无效，请重新选择应用。");
        }

        WasapiRecorder? recorder = null;
        try
        {
            WasapiRecorderBuilder builder = new WasapiRecorderBuilder()
                .WithProcessLoopback(processId, ProcessLoopbackMode.IncludeTargetProcessTree)
                .WithSharedMode()
                .WithFormat(EngineFormat)
                .WithBufferLength(100);
            recorder = await builder.BuildAsync().ConfigureAwait(false);
            return new CapturePipeline(recorder, device: null, displayName, isProcessLoopback: true);
        }
        catch
        {
            recorder?.Dispose();
            throw;
        }
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        Volatile.Write(ref _stopping, 0);
        _recorder.StartRecording();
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
            _recorder.StopRecording();
        }
        catch
        {
            // The recorder may already have stopped; disposal below still releases resources.
        }
    }

    public int Read(Span<float> buffer)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        Span<byte> bytes = MemoryMarshal.AsBytes(buffer);
        int read = _buffer.Read(bytes);
        if (read < bytes.Length)
        {
            bytes[read..].Clear();
        }

        // BufferedWaveProvider is configured with ReadFully, so normal operation always fills
        // the whole span. Returning buffer.Length keeps downstream pull-based providers happy.
        return buffer.Length;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Stop();
        _recorder.DataAvailable -= OnDataAvailable;
        _recorder.RecordingStopped -= OnRecordingStopped;
        try
        {
            _recorder.Dispose();
        }
        finally
        {
            _device?.Dispose();
        }
    }

    private static CapturePipeline CreateDevice(MMDevice device, bool loopback)
    {
        ArgumentNullException.ThrowIfNull(device);
        WasapiRecorder? recorder = null;
        try
        {
            string name = SafeFriendlyName(device);
            WasapiRecorderBuilder builder = new WasapiRecorderBuilder()
                .WithDevice(device)
                .WithSharedMode()
                .WithFormat(EngineFormat)
                .WithBufferLength(100);
            if (loopback)
            {
                builder = builder.WithLoopbackCapture();
            }

            recorder = builder.Build();
            return new CapturePipeline(recorder, device, name, isProcessLoopback: false);
        }
        catch
        {
            recorder?.Dispose();
            device.Dispose();
            throw;
        }
    }

    private static string SafeFriendlyName(MMDevice device)
    {
        try
        {
            return device.FriendlyName;
        }
        catch
        {
            return "音频设备";
        }
    }

    private void OnDataAvailable(
        ReadOnlySpan<byte> buffer,
        AudioClientBufferFlags flags,
        long devicePosition,
        long qpcPosition)
    {
        if (buffer.IsEmpty || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            _buffer.AddSamples(buffer);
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

        string context = _isProcessLoopback
            ? "所选应用的音频捕获已停止，应用可能已经退出，或音频路由发生了变化。"
            : "音频采集已停止，设备可能已被拔出、停用或独占。";
        string message = e.Exception is null
            ? context
            : $"{context}（{e.Exception.Message}）";
        Faulted?.Invoke(this, new CaptureFaultedEventArgs(message, e.Exception));
    }
}
