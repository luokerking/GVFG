using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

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

    /// <summary>
    /// Lists applications that can be chosen as a process-loopback source. The list is the union of
    /// processes with active audio sessions (marked as "playing") and running windowed applications.
    /// The current process and system-sounds sessions are excluded.
    /// </summary>
    public IReadOnlyList<AudioApplicationInfo> GetAudioApplications()
    {
        uint ownProcessId = (uint)Environment.ProcessId;
        Dictionary<uint, ApplicationAccumulator> applications = new();

        try
        {
            using MMDeviceEnumerator enumerator = new();
            foreach (MMDevice device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                try
                {
                    using AudioSessionManager sessionManager = device.AudioSessionManager;
                    using SessionCollection sessions = sessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        try
                        {
                            using AudioSessionControl session = sessions[i];
                            if (session.State != AudioSessionState.AudioSessionStateActive || session.IsSystemSoundsSession)
                            {
                                continue;
                            }

                            uint processId = session.GetProcessID;
                            if (processId != 0)
                            {
                                AddApplication(applications, processId, ownProcessId, isPlaying: true);
                            }
                        }
                        catch
                        {
                            // A session can disappear while enumerating; skip it.
                        }
                    }
                }
                catch
                {
                    // Some endpoints expose no session manager; ignore them.
                }
                finally
                {
                    device.Dispose();
                }
            }
        }
        catch
        {
            // Fall back to the windowed-process list below.
        }

        try
        {
            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    if ((uint)process.Id == ownProcessId || process.SessionId == 0)
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(process.MainWindowTitle))
                    {
                        AddApplication(applications, (uint)process.Id, ownProcessId, isPlaying: false);
                    }
                }
                catch
                {
                    // Processes can exit or deny access between calls.
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch
        {
            // Return whatever was found above.
        }

        return applications
            .Select(pair => new AudioApplicationInfo(
                pair.Key,
                pair.Value.DisplayName,
                pair.Value.ProcessName,
                pair.Value.IsPlaying))
            .OrderByDescending(app => app.IsPlaying)
            .ThenBy(app => app.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(app => app.ProcessId)
            .ToList();
    }

    private static void AddApplication(
        Dictionary<uint, ApplicationAccumulator> applications,
        uint processId,
        uint ownProcessId,
        bool isPlaying)
    {
        if (processId == 0 || processId == ownProcessId)
        {
            return;
        }

        if (applications.TryGetValue(processId, out ApplicationAccumulator? existing))
        {
            if (isPlaying && !existing.IsPlaying)
            {
                applications[processId] = existing with { IsPlaying = true };
            }

            return;
        }

        try
        {
            using Process process = Process.GetProcessById((int)processId);
            string processName = process.ProcessName;
            string title = process.MainWindowTitle;
            string displayName = string.IsNullOrWhiteSpace(title) ? processName : title.Trim();
            applications[processId] = new ApplicationAccumulator(displayName, processName, isPlaying);
        }
        catch
        {
            // The process exited before its information could be read.
        }
    }

    private sealed record ApplicationAccumulator(string DisplayName, string ProcessName, bool IsPlaying);
}
