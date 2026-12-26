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

    public int Read(Span<float> buffer)
    {
        int count = buffer.Length;
        int frames = count / 2;
        int stereoCount = frames * 2;

        if (stereoCount > 0)
        {
            buffer[..stereoCount].Clear();
        }

        if (count > stereoCount)
        {
            buffer[stereoCount] = 0f;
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
            Span<float> system = _systemScratch.AsSpan(0, stereoCount);
            int read = _systemSource.Read(system);
            if (read < stereoCount)
            {
                system[read..].Clear();
            }

            if (stereoCount > 0)
            {
                SystemMeter.Add(system, systemGain);
            }

            if (systemGain > 0f)
            {
                for (int i = 0; i < stereoCount; i++)
                {
                    buffer[i] += system[i] * systemGain;
                }
            }
        }
        else
        {
            SystemMeter.Decay();
        }

        if (_voiceFx is not null)
        {
            Span<float> microphone = _microphoneScratch.AsSpan(0, frames);
            int read = _voiceFx.Read(microphone);
            if (read < frames)
            {
                microphone[read..].Clear();
            }

            if (frames > 0)
            {
                MicrophoneMeter.AddMono(microphone, microphoneGain);
            }

            if (microphoneGain > 0f)
            {
                for (int frame = 0; frame < frames; frame++)
                {
                    float value = microphone[frame] * microphoneGain;
                    buffer[frame * 2] += value;
                    buffer[frame * 2 + 1] += value;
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
                buffer[i] *= masterGain;
            }
        }

        for (int i = 0; i < stereoCount; i++)
        {
            buffer[i] = AudioMath.SoftLimit(buffer[i]);
        }

        if (stereoCount > 0)
        {
            OutputMeter.Add(buffer[..stereoCount]);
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
