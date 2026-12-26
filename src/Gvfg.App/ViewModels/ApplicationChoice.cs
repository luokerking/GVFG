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
        string badge)
    {
        Id = id;
        ProcessId = processId;
        ProcessName = processName;
        Name = name;
        Detail = detail;
        Badge = badge;
    }

    public string Id { get; }

    public uint? ProcessId { get; }

    public string? ProcessName { get; }

    public string Name { get; }

    public string Detail { get; }

    public string Badge { get; }

    public bool HasBadge => !string.IsNullOrWhiteSpace(Badge);

    public bool IsPlaceholder => ProcessId is null;

    public static ApplicationChoice None(string label) =>
        new(NoneId, null, null, label, string.Empty, string.Empty);

    public static ApplicationChoice From(AudioApplicationInfo application) =>
        new(
            application.ProcessId.ToString(CultureInfo.InvariantCulture),
            application.ProcessId,
            application.ProcessName,
            application.DisplayName,
            $"{application.ProcessName} · PID {application.ProcessId}",
            application.IsPlaying ? "正在播放" : "运行中");

    public override string ToString() => Name;
}
