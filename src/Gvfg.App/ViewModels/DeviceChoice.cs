using Gvfg.Audio;

namespace Gvfg.App.ViewModels;

/// <summary>A ComboBox row for an audio endpoint, including the synthetic "none" choice.</summary>
public sealed class DeviceChoice
{
    public const string NoneId = "none";

    private DeviceChoice(string id, string name, string badge, bool isPlaceholder, AudioDeviceInfo? device)
    {
        Id = id;
        Name = name;
        Badge = badge;
        IsPlaceholder = isPlaceholder;
        Device = device;
    }

    public string Id { get; }

    public string Name { get; }

    public string Badge { get; }

    public bool IsPlaceholder { get; }

    public AudioDeviceInfo? Device { get; }

    public bool HasBadge => !string.IsNullOrWhiteSpace(Badge);

    public static DeviceChoice None(string label) => new(NoneId, label, string.Empty, true, null);

    public static DeviceChoice From(AudioDeviceInfo device, bool isDefaultBadge = false)
    {
        string badge = device.IsLikelyVirtual
            ? "虚拟声卡"
            : device.IsDefault || isDefaultBadge
                ? "默认设备"
                : string.Empty;
        return new DeviceChoice(device.Id, device.Name, badge, false, device);
    }

    public override string ToString() => Name;
}
