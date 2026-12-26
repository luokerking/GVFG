namespace Gvfg.App.Services;

/// <summary>Everything GVFG remembers between launches. Stored locally as JSON.</summary>
public sealed class AppSettings
{
    public string? OutputDeviceId { get; set; }

    public string? SystemDeviceId { get; set; }

    public string? MicrophoneDeviceId { get; set; }

    /// <summary>"PlaybackDevice" (whole endpoint) or "Application" (process-tree loopback).</summary>
    public string SystemCaptureMode { get; set; } = "PlaybackDevice";

    public uint? SystemApplicationProcessId { get; set; }

    public string? SystemApplicationProcessName { get; set; }

    public bool SystemEnabled { get; set; }

    public double SystemGainPercent { get; set; } = 85;

    public bool MicrophoneEnabled { get; set; } = true;

    public double MicrophoneGainPercent { get; set; } = 100;

    public double MasterGainPercent { get; set; } = 100;

    public bool VoiceChangerEnabled { get; set; }

    public string VoicePresetId { get; set; } = "original";

    public string LastEffectPresetId { get; set; } = "minion";

    public double PitchOffset { get; set; }

    public double WarmthOffset { get; set; }

    public double EchoOffset { get; set; }

    public double DriveOffset { get; set; }

    public int LatencyMilliseconds { get; set; } = 30;

    public bool HotkeysEnabled { get; set; } = true;

    public bool MinimizeToTrayOnClose { get; set; } = true;

    public bool SetupBannerDismissed { get; set; }

    /// <summary>"Dark" (default) or "Light" interface theme.</summary>
    public string ThemeMode { get; set; } = "Dark";
}
