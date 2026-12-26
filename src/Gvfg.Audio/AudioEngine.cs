using System.Diagnostics;
using System.Runtime.InteropServices;
using Gvfg.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Gvfg.Audio;

/// <summary>
/// Coordinates the complete audio graph:
/// system audio source (device loopback or process-tree loopback) + microphone
/// -> voice FX -> mix -> virtual cable playback endpoint.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private const int MinimumLatencyMs = 10;
    private const int MaximumLatencyMs = 200;
    private const int ProcessLoopbackMinimumBuild = 19041;

    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly object _stateGate = new();
    private readonly object _runtimeGate = new();
    private readonly DeviceService _deviceService;

    private RuntimeAudioSettings _runtime = RuntimeAudioSettings.Default;
    private WasapiPlayer? _output;
    private MMDevice? _outputDevice;
    private CapturePipeline? _systemCapture;
    private CapturePipeline? _microphoneCapture;
    private AudioMixer? _mixer;
    private EngineState _state = EngineState.Stopped;
    private string? _lastError;
    private int _disposed;

    public AudioEngine()
        : this(new DeviceService())
    {
    }

    public AudioEngine(DeviceService deviceService)
    {
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
    }

    public event EventHandler<EngineStateChangedEventArgs>? StateChanged;

    public EngineState State
    {
        get
        {
            lock (_stateGate)
            {
                return _state;
            }
        }
    }

    public string? LastError
    {
        get
        {
            lock (_stateGate)
            {
                return _lastError;
            }
        }
    }

    public void UpdateRuntime(RuntimeAudioSettings runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);

        lock (_runtimeGate)
        {
            _runtime = runtime;
            _mixer?.UpdateRuntime(runtime);
        }
    }

    public EngineLevels GetLevels()
    {
        AudioMixer? mixer;
        lock (_runtimeGate)
        {
            mixer = _mixer;
        }

        if (mixer is null)
        {
            return new EngineLevels(0f, 0f, 0f, 0f, 0f, 0f);
        }

        return new EngineLevels(
            mixer.SystemMeter.Rms,
            mixer.SystemMeter.Peak,
            mixer.MicrophoneMeter.Rms,
            mixer.MicrophoneMeter.Peak,
            mixer.OutputMeter.Rms,
            mixer.OutputMeter.Peak);
    }

    public async Task StartAsync(
        AudioEngineOptions options,
        RuntimeAudioSettings? runtime = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (runtime is not null)
        {
            UpdateRuntime(runtime);
        }

        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (State == EngineState.Running)
            {
                return;
            }

            SetState(EngineState.Starting, "正在启动音频引擎…");
            try
            {
                await Task.Run(async () => await StartCoreAsync(options).ConfigureAwait(false), CancellationToken.None)
                    .ConfigureAwait(false);
                SetState(EngineState.Running, "音频链路已接通");
            }
            catch (Exception exception)
            {
                string message = exception is AudioEngineException
                    ? exception.Message
                    : DescribeStartError(exception);
                SetState(EngineState.Faulted, message);

                if (exception is AudioEngineException)
                {
                    throw;
                }

                throw new AudioEngineException(message, exception);
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (State == EngineState.Stopped)
            {
                return;
            }

            SetState(EngineState.Stopping, "正在停止音频引擎…");
            await Task.Run(CleanupCore, CancellationToken.None).ConfigureAwait(false);
            SetState(EngineState.Stopped, "音频引擎已停止");
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public void Dispose()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            StopAsync().GetAwaiter().GetResult();
        }
        catch
        {
            CleanupCore();
        }

        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _lifecycle.Dispose();
        }
    }

    private async Task StartCoreAsync(AudioEngineOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.OutputDeviceId))
        {
            throw new AudioEngineException("还没有选择虚拟麦克风输出。请先安装虚拟声卡，再在输出卡片中选择它的播放端。");
        }

        bool captureApplication = options.SystemCaptureMode == SystemAudioCaptureMode.Application;
        if (captureApplication)
        {
            if (options.SystemProcessId is null or 0)
            {
                throw new AudioEngineException("还没有选择要捕获的应用。请在「电脑声音」里选择一个正在播放或运行的应用，再启动广播。");
            }

            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, ProcessLoopbackMinimumBuild))
            {
                throw new AudioEngineException("按应用捕获需要 Windows 10 2004（Build 19041）或更高版本。请改用「整台播放设备」模式。");
            }
        }
        else if (!string.IsNullOrWhiteSpace(options.SystemPlaybackDeviceId) &&
                 string.Equals(options.SystemPlaybackDeviceId, options.OutputDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            throw new AudioEngineException("电脑声音来源不能与虚拟声卡输出相同，否则会把输出再次录回，形成回环啸叫。");
        }

        int latencyMs = Math.Clamp(options.LatencyMilliseconds, MinimumLatencyMs, MaximumLatencyMs);
        MMDevice? outputDevice = null;
        CapturePipeline? system = null;
        CapturePipeline? microphone = null;
        WasapiPlayer? output = null;
        AudioMixer? mixer = null;
        bool handedToFields = false;

        try
        {
            outputDevice = _deviceService.OpenDevice(options.OutputDeviceId, AudioFlow.Playback);

            if (captureApplication)
            {
                uint processId = options.SystemProcessId!.Value;
                string processName = DescribeProcess(processId);
                system = await CapturePipeline.CreateProcessLoopbackAsync(processId, processName).ConfigureAwait(false);
            }
            else if (!string.IsNullOrWhiteSpace(options.SystemPlaybackDeviceId))
            {
                system = CapturePipeline.CreateLoopback(
                    _deviceService.OpenDevice(options.SystemPlaybackDeviceId, AudioFlow.Playback));
            }

            if (!string.IsNullOrWhiteSpace(options.MicrophoneDeviceId))
            {
                microphone = CapturePipeline.CreateMicrophone(
                    _deviceService.OpenDevice(options.MicrophoneDeviceId, AudioFlow.Capture));
            }

            VoiceFxSampleProvider? voiceFx = null;
            if (microphone is not null)
            {
                StereoToMonoSampleProvider mono = new(microphone)
                {
                    LeftVolume = 0.5f,
                    RightVolume = 0.5f,
                };
                voiceFx = new VoiceFxSampleProvider(mono);
            }

            mixer = new AudioMixer(system, voiceFx);
            output = new WasapiPlayerBuilder()
                .WithDevice(outputDevice)
                .WithSharedMode()
                .WithLatency(latencyMs)
                .Build();
            output.PlaybackStopped += OnPlaybackStopped;
            output.Init(new MixWaveProvider(mixer));

            if (system is not null)
            {
                system.Faulted += OnCaptureFaulted;
            }

            if (microphone is not null)
            {
                microphone.Faulted += OnCaptureFaulted;
            }

            lock (_runtimeGate)
            {
                mixer.UpdateRuntime(_runtime);
                _outputDevice = outputDevice;
                _output = output;
                _systemCapture = system;
                _microphoneCapture = microphone;
                _mixer = mixer;
            }

            handedToFields = true;

            system?.Start();
            microphone?.Start();
            output.Play();

            outputDevice = null;
            system = null;
            microphone = null;
            output = null;
            mixer = null;
        }
        catch (Exception exception)
        {
            if (handedToFields)
            {
                CleanupCore();
            }
            else
            {
                if (output is not null)
                {
                    output.PlaybackStopped -= OnPlaybackStopped;
                    TryDispose(output);
                }

                if (system is not null)
                {
                    system.Faulted -= OnCaptureFaulted;
                    TryDispose(system);
                }

                if (microphone is not null)
                {
                    microphone.Faulted -= OnCaptureFaulted;
                    TryDispose(microphone);
                }

                TryDispose(outputDevice);
            }

            if (exception is AudioEngineException)
            {
                throw;
            }

            throw new AudioEngineException(DescribeStartError(exception), exception);
        }
    }

    private void CleanupCore()
    {
        WasapiPlayer? output;
        MMDevice? outputDevice;
        CapturePipeline? system;
        CapturePipeline? microphone;

        lock (_runtimeGate)
        {
            output = _output;
            outputDevice = _outputDevice;
            system = _systemCapture;
            microphone = _microphoneCapture;
            _output = null;
            _outputDevice = null;
            _systemCapture = null;
            _microphoneCapture = null;
            _mixer = null;
        }

        if (output is not null)
        {
            output.PlaybackStopped -= OnPlaybackStopped;
            try
            {
                output.Stop();
            }
            catch
            {
                // Continue disposing; the device may already be gone.
            }

            TryDispose(output);
        }

        if (system is not null)
        {
            system.Faulted -= OnCaptureFaulted;
            TryDispose(system);
        }

        if (microphone is not null)
        {
            microphone.Faulted -= OnCaptureFaulted;
            TryDispose(microphone);
        }

        TryDispose(outputDevice);
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        string message = e.Exception is null
            ? "音频输出已中断，虚拟声卡可能被移除、停用或正在被独占。"
            : $"音频输出中断：{DescribeException(e.Exception)}";
        TriggerFault(message);
    }

    private void OnCaptureFaulted(object? sender, CaptureFaultedEventArgs e) => TriggerFault(e.Message);

    private void TriggerFault(string message)
    {
        lock (_stateGate)
        {
            if (_state != EngineState.Running)
            {
                return;
            }

            _state = EngineState.Faulted;
            _lastError = message;
        }

        StateChanged?.Invoke(this, new EngineStateChangedEventArgs(EngineState.Faulted, message));

        _ = Task.Run(async () =>
        {
            await _lifecycle.WaitAsync().ConfigureAwait(false);
            try
            {
                if (State == EngineState.Faulted)
                {
                    CleanupCore();
                }
            }
            finally
            {
                _lifecycle.Release();
            }
        });
    }

    private void SetState(EngineState state, string? message)
    {
        lock (_stateGate)
        {
            _state = state;
            _lastError = state == EngineState.Faulted ? message : null;
        }

        StateChanged?.Invoke(this, new EngineStateChangedEventArgs(state, message));
    }

    private static string DescribeProcess(uint processId)
    {
        try
        {
            using Process process = Process.GetProcessById((int)processId);
            return string.IsNullOrWhiteSpace(process.MainWindowTitle) ? process.ProcessName : process.MainWindowTitle;
        }
        catch
        {
            return $"应用（PID {processId}）";
        }
    }

    private static string DescribeStartError(Exception exception) =>
        $"无法启动音频引擎：{DescribeException(exception)}";

    private static string DescribeException(Exception exception)
    {
        if (exception is COMException comException)
        {
            return comException.ErrorCode switch
            {
                unchecked((int)0x88890008) => "音频设备不支持当前采样格式。",
                unchecked((int)0x8889000A) => "音频设备正被其他程序独占，请关闭占用它的程序后重试。",
                unchecked((int)0x88890004) => "音频设备已断开或不可用，请刷新设备列表。",
                unchecked((int)0x80070005) => "没有权限访问该音频设备。",
                _ => $"{comException.Message}（0x{comException.ErrorCode:X8}）",
            };
        }

        return exception.Message;
    }

    private static void TryDispose(IDisposable? resource)
    {
        try
        {
            resource?.Dispose();
        }
        catch
        {
            // Disposal is best-effort during recovery paths.
        }
    }
}
