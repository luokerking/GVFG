using Gvfg.Core.Audio;

namespace Gvfg.Audio;

public enum AudioFlow
{
    Playback,
    Capture,
}

public enum EngineState
{
    Stopped,
    Starting,
    Running,
    Stopping,
    Faulted,
}

/// <summary>A selectable Windows audio endpoint, independent of NAudio types.</summary>
public sealed record AudioDeviceInfo(
    string Id,
    string Name,
    AudioFlow Flow,
    bool IsDefault,
    bool IsLikelyVirtual,
    string? PairedCaptureNameHint)
{
    public override string ToString() => Name;
}

public sealed record DeviceCatalog(
    IReadOnlyList<AudioDeviceInfo> Playback,
    IReadOnlyList<AudioDeviceInfo> Capture,
    string? DefaultPlaybackId,
    string? DefaultCaptureId);

public enum SystemAudioCaptureMode
{
    /// <summary>Capture everything rendered to the selected playback endpoint (works on all supported Windows versions).</summary>
    PlaybackDevice,

    /// <summary>Capture only the selected process and its children (Windows 10 2004+). No game audio is included.</summary>
    Application,
}

/// <summary>A running application that can be chosen as a process-loopback source.</summary>
public sealed record AudioApplicationInfo(
    uint ProcessId,
    string DisplayName,
    string ProcessName,
    bool IsPlaying);

/// <summary>Immutable device selection used when the engine is started.</summary>
public sealed record AudioEngineOptions(
    string OutputDeviceId,
    string? SystemPlaybackDeviceId,
    string? MicrophoneDeviceId,
    int LatencyMilliseconds = 30,
    SystemAudioCaptureMode SystemCaptureMode = SystemAudioCaptureMode.PlaybackDevice,
    uint? SystemProcessId = null);

/// <summary>Mutable-in-place runtime settings; replaced atomically via <see cref="AudioEngine.UpdateRuntime"/>.</summary>
public sealed record RuntimeAudioSettings(
    bool SystemEnabled,
    float SystemGain,
    bool MicrophoneEnabled,
    float MicrophoneGain,
    bool VoiceChangerEnabled,
    VoiceParameters VoiceParameters,
    float MasterGain)
{
    public static RuntimeAudioSettings Default { get; } = new(
        SystemEnabled: false,
        SystemGain: 0.85f,
        MicrophoneEnabled: true,
        MicrophoneGain: 1f,
        VoiceChangerEnabled: false,
        VoiceParameters: VoiceParameters.Dry,
        MasterGain: 1f);
}

public sealed record EngineLevels(
    float SystemRms,
    float SystemPeak,
    float MicrophoneRms,
    float MicrophonePeak,
    float OutputRms,
    float OutputPeak);

public sealed class EngineStateChangedEventArgs : EventArgs
{
    public EngineStateChangedEventArgs(EngineState state, string? message)
    {
        State = state;
        Message = message;
    }

    public EngineState State { get; }

    public string? Message { get; }
}

public sealed class AudioEngineException : Exception
{
    public AudioEngineException(string message)
        : base(message)
    {
    }

    public AudioEngineException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
