using Gvfg.Core.Audio;
using NAudio.Wave;

namespace Gvfg.Audio;

/// <summary>
/// Pull-based 48 kHz stereo mixer. It drains every available source even when muted,
/// meters the signal after gain, soft-limits the mix, and returns silence on underruns.
/// </summary>
internal sealed class AudioMixer : ISampleProvider
{
    private readonly ISampleProvider? _systemSource;
    private readonly VoiceFxSampleProvider? _voiceFx;
    private readonly object _runtimeGate = new();
    private RuntimeAudioSettings _runtime = RuntimeAudioSettings.Default;
    private float[] _systemScratch = [];
    private float[] _microphoneScratch = [];

    public AudioMixer(ISampleProvider? systemSource, VoiceFxSampleProvider? voiceFx)
    {
        if (systemSource is not null)
        {
            WaveFormat format = systemSource.WaveFormat;
            if (format.SampleRate != AudioConstants.SampleRate || format.Channels != AudioConstants.Channels)
            {
                throw new ArgumentException("System source must be 48 kHz stereo.", nameof(systemSource));
            }
        }

        _systemSource = systemSource;
        _voiceFx = voiceFx;
    }

    public WaveFormat WaveFormat { get; } =
        WaveFormat.CreateIeeeFloatWaveFormat(AudioConstants.SampleRate, AudioConstants.Channels);

    public LevelMeter SystemMeter { get; } = new();

    public LevelMeter MicrophoneMeter { get; } = new();

    public LevelMeter OutputMeter { get; } = new();

    public void UpdateRuntime(RuntimeAudioSettings runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);

        lock (_runtimeGate)
        {
            _runtime = runtime;
            _voiceFx?.Configure(runtime.VoiceParameters, runtime.VoiceChangerEnabled && runtime.MicrophoneEnabled);
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int frames = count / 2;
        int stereoCount = frames * 2;

        if (stereoCount > 0)
        {
            Array.Clear(buffer, offset, stereoCount);
        }

        if (count > stereoCount)
        {
            buffer[offset + stereoCount] = 0f;
        }

        EnsureCapacity(ref _systemScratch, stereoCount);
        EnsureCapacity(ref _microphoneScratch, frames);

        RuntimeAudioSettings runtime;
        lock (_runtimeGate)
        {
            runtime = _runtime;
        }

        float systemGain = runtime.SystemEnabled ? Math.Clamp(runtime.SystemGain, 0f, 2f) : 0f;
        float microphoneGain = runtime.MicrophoneEnabled ? Math.Clamp(runtime.MicrophoneGain, 0f, 2f) : 0f;
        float masterGain = Math.Clamp(runtime.MasterGain, 0f, 2f);

        if (_systemSource is not null)
        {
            int read = _systemSource.Read(_systemScratch, 0, stereoCount);
            if (read < stereoCount)
            {
                Array.Clear(_systemScratch, read, stereoCount - read);
            }

            if (stereoCount > 0)
            {
                SystemMeter.Add(_systemScratch.AsSpan(0, stereoCount), systemGain);
            }

            if (systemGain > 0f)
            {
                for (int i = 0; i < stereoCount; i++)
                {
                    buffer[offset + i] += _systemScratch[i] * systemGain;
                }
            }
        }
        else
        {
            SystemMeter.Decay();
        }

        if (_voiceFx is not null)
        {
            int read = _voiceFx.Read(_microphoneScratch, 0, frames);
            if (read < frames)
            {
                Array.Clear(_microphoneScratch, read, frames - read);
            }

            if (frames > 0)
            {
                MicrophoneMeter.AddMono(_microphoneScratch.AsSpan(0, frames), microphoneGain);
            }

            if (microphoneGain > 0f)
            {
                for (int frame = 0; frame < frames; frame++)
                {
                    float value = _microphoneScratch[frame] * microphoneGain;
                    buffer[offset + frame * 2] += value;
                    buffer[offset + frame * 2 + 1] += value;
                }
            }
        }
        else
        {
            MicrophoneMeter.Decay();
        }

        if (masterGain != 1f)
        {
            for (int i = 0; i < stereoCount; i++)
            {
                buffer[offset + i] *= masterGain;
            }
        }

        for (int i = 0; i < stereoCount; i++)
        {
            buffer[offset + i] = AudioMath.SoftLimit(buffer[offset + i]);
        }

        if (stereoCount > 0)
        {
            OutputMeter.Add(buffer.AsSpan(offset, stereoCount));
        }

        return count;
    }

    private static void EnsureCapacity(ref float[] buffer, int required)
    {
        if (buffer.Length < required)
        {
            buffer = new float[Math.Max(required, 1024)];
        }
    }
}
