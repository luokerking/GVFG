using System.Globalization;
using Gvfg.Audio;

namespace Gvfg.App.ViewModels;

/// <summary>A ComboBox row for a process-loopback source application, plus a "none" placeholder.</summary>
public sealed class ApplicationChoice
{
    public const string NoneId = "none";

    private ApplicationChoice(
        string id,
        uint? processId,
        string? processName,
        string name,
        string detail,
        string badge,
        bool isPlaying)
    {
        Id = id;
        ProcessId = processId;
        ProcessName = processName;
        Name = name;
        Detail = detail;
        Badge = badge;
        IsPlaying = isPlaying;
    }

    public string Id { get; }

    public uint? ProcessId { get; }

    public string? ProcessName { get; }

    public string Name { get; }

    public string Detail { get; }

    public string Badge { get; }

    public bool HasBadge => !string.IsNullOrWhiteSpace(Badge);

    public bool IsPlaceholder => ProcessId is null;

    public bool IsPlaying { get; }

    public static ApplicationChoice None(string label) =>
        new(NoneId, null, null, label, string.Empty, string.Empty, false);

    public static ApplicationChoice From(AudioApplicationInfo application) =>
        new(
            application.ProcessId.ToString(CultureInfo.InvariantCulture),
            application.ProcessId,
            application.ProcessName,
            application.DisplayName,
            $"{application.ProcessName} · PID {application.ProcessId}",
            application.IsPlaying ? "正在播放" : "运行中",
            application.IsPlaying);

    public override string ToString() => Name;
}
