using NAudio.CoreAudioApi;

namespace Gvfg.Audio;

/// <summary>Enumerates Windows audio endpoints and flags common virtual cables.</summary>
public sealed class DeviceService
{
    private static readonly string[] VirtualKeywords =
    [
        "cable input",
        "cable output",
        "vb-audio",
        "voicemeeter",
        "virtual audio cable",
        "virtual cable",
        "vbcable",
        "gvfg virtual",
        "scream",
        "steam streaming",
        "virtual microphone",
        "virtual speaker",
    ];

    public DeviceCatalog GetCatalog()
    {
        using MMDeviceEnumerator enumerator = new();
        string? defaultPlayback = TryGetDefaultId(enumerator, DataFlow.Render, Role.Multimedia);
        string? defaultCapture = TryGetDefaultId(enumerator, DataFlow.Capture, Role.Communications);

        List<AudioDeviceInfo> playback = Enumerate(enumerator, DataFlow.Render, AudioFlow.Playback, defaultPlayback);
        List<AudioDeviceInfo> capture = Enumerate(enumerator, DataFlow.Capture, AudioFlow.Capture, defaultCapture);

        return new DeviceCatalog(playback, capture, defaultPlayback, defaultCapture);
    }

    /// <summary>Opens a live endpoint by ID. The caller owns and must dispose the returned device.</summary>
    public MMDevice OpenDevice(string deviceId, AudioFlow flow)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            throw new ArgumentException("Audio device ID must not be empty.", nameof(deviceId));
        }

        using MMDeviceEnumerator enumerator = new();
        DataFlow dataFlow = flow == AudioFlow.Playback ? DataFlow.Render : DataFlow.Capture;
        MMDevice device = enumerator.GetDevice(deviceId);
        if (device.DataFlow != dataFlow)
        {
            device.Dispose();
            throw new AudioEngineException("所选音频端点的方向不匹配，请刷新设备列表后重试。");
        }

        return device;
    }

    private static string? TryGetDefaultId(MMDeviceEnumerator enumerator, DataFlow flow, Role role)
    {
        try
        {
            using MMDevice device = enumerator.GetDefaultAudioEndpoint(flow, role);
            return device.ID;
        }
        catch
        {
            return null;
        }
    }

    private static List<AudioDeviceInfo> Enumerate(
        MMDeviceEnumerator enumerator,
        DataFlow dataFlow,
        AudioFlow flow,
        string? defaultId)
    {
        var result = new List<AudioDeviceInfo>();
        MMDeviceCollection devices;
        try
        {
            devices = enumerator.EnumerateAudioEndPoints(dataFlow, DeviceState.Active);
        }
        catch
        {
            return result;
        }

        foreach (MMDevice device in devices)
        {
            try
            {
                string name = device.FriendlyName;
                bool isVirtual = IsLikelyVirtual(name);
                string? hint = flow == AudioFlow.Playback ? GetPairedCaptureHint(name, isVirtual) : null;
                result.Add(new AudioDeviceInfo(
                    device.ID,
                    name,
                    flow,
                    string.Equals(device.ID, defaultId, StringComparison.OrdinalIgnoreCase),
                    isVirtual,
                    hint));
            }
            catch
            {
                // A device can disappear while the list is being enumerated; skip it.
            }
            finally
            {
                device.Dispose();
            }
        }

        return result
            .OrderByDescending(device => device.IsDefault)
            .ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static bool IsLikelyVirtual(string friendlyName)
    {
        if (string.IsNullOrWhiteSpace(friendlyName))
        {
            return false;
        }

        foreach (string keyword in VirtualKeywords)
        {
            if (friendlyName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Suggests the recording endpoint that a game should select for a virtual playback endpoint.</summary>
    public static string? GetPairedCaptureHint(string playbackName, bool isLikelyVirtual = false)
    {
        string name = playbackName;

        if (name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))
        {
            return "CABLE Output";
        }

        if (name.Contains("VoiceMeeter Aux Input", StringComparison.OrdinalIgnoreCase))
        {
            return "VoiceMeeter Aux Output";
        }

        if (name.Contains("VoiceMeeter Input", StringComparison.OrdinalIgnoreCase))
        {
            return "VoiceMeeter Output";
        }

        if (name.Contains("VoiceMeeter VAIO", StringComparison.OrdinalIgnoreCase))
        {
            return "VoiceMeeter Output";
        }

        if (name.Contains("Line 1", StringComparison.OrdinalIgnoreCase) &&
            name.Contains("Virtual Audio Cable", StringComparison.OrdinalIgnoreCase))
        {
            return "Line 1";
        }

        if (name.Contains("GVFG Virtual", StringComparison.OrdinalIgnoreCase))
        {
            return name.Replace("Input", "Microphone", StringComparison.OrdinalIgnoreCase);
        }

        return isLikelyVirtual || IsLikelyVirtual(name) ? name : null;
    }
}
