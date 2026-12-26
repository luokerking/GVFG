using Gvfg.Audio;
using Gvfg.Core.Audio;
using NAudio.Wave;

namespace Gvfg.Core.Tests;

internal static class AudioTests
{
    [Test]
    public static void LevelMeter_TracksSignalThenReleases()
    {
        LevelMeter meter = new();
        float[] signal = Enumerable.Repeat(0.5f, 960).ToArray();
        for (int i = 0; i < 30; i++)
        {
            meter.Add(signal);
        }

        Assert.Near(0.5d, meter.Rms, 0.01d);
        Assert.Near(0.5d, meter.Peak, 0.01d);

        for (int i = 0; i < 80; i++)
        {
            meter.Decay();
        }

        Assert.True(meter.Rms < 0.01f, $"Meter should release, got {meter.Rms}.");
        Assert.True(meter.Peak < 0.01f, $"Peak should release, got {meter.Peak}.");
    }

    [Test]
    public static void LevelMeter_AppliesGainBeforeMeasuring()
    {
        LevelMeter meter = new();
        float[] signal = Enumerable.Repeat(0.25f, 960).ToArray();
        for (int i = 0; i < 30; i++)
        {
            meter.Add(signal, 0.5f);
        }

        Assert.Near(0.125d, meter.Rms, 0.004d);
    }

    [Test]
    public static void Mixer_SumsSystemAndMicrophoneWithGains()
    {
        SignalSampleProvider system = SignalSampleProvider.Constant(48_000, 2, 0.2f);
        SignalSampleProvider microphone = SignalSampleProvider.Constant(48_000, 1, 0.1f);
        AudioMixer mixer = CreateMixer(system, microphone, out _);

        mixer.UpdateRuntime(CreateRuntime(systemOn: true, systemGain: 0.5f, microphoneOn: true, microphoneGain: 1f));
        float[] output = DspTestHelpers.ReadAll(mixer, 960);

        Assert.Near(0.2d, output[0], 1e-5d, "0.2*0.5 + 0.1*1 should be 0.2.");
        Assert.Near(0.2d, output[1], 1e-5d);
        Assert.True(mixer.SystemMeter.Rms > 0.01f);
        Assert.True(mixer.MicrophoneMeter.Rms > 0.01f);
        Assert.True(mixer.OutputMeter.Rms > 0.01f);
    }

    [Test]
    public static void Mixer_DrainsSourcesWhileMuted()
    {
        SignalSampleProvider system = SignalSampleProvider.Constant(48_000, 2, 0.2f);
        SignalSampleProvider microphone = SignalSampleProvider.Constant(48_000, 1, 0.1f);
        AudioMixer mixer = CreateMixer(system, microphone, out _);

        mixer.UpdateRuntime(CreateRuntime(systemOn: false, systemGain: 1f, microphoneOn: false, microphoneGain: 1f));

        for (int i = 0; i < 4; i++)
        {
            float[] silence = DspTestHelpers.ReadAll(mixer, 960);
            Assert.True(silence.All(sample => sample == 0f), "Both sources muted should produce silence.");
        }

        Assert.Equal(4 * 960, system.SamplesRequested);
        Assert.Equal(4 * 480, microphone.SamplesRequested);
    }

    [Test]
    public static void Mixer_AppliesMasterGainAndSoftLimiter()
    {
        SignalSampleProvider system = SignalSampleProvider.Constant(48_000, 2, 0.7f);
        SignalSampleProvider microphone = SignalSampleProvider.Constant(48_000, 1, 0.7f);
        AudioMixer mixer = CreateMixer(system, microphone, out _);
        mixer.UpdateRuntime(CreateRuntime(systemOn: true, systemGain: 1f, microphoneOn: true, microphoneGain: 1f, masterGain: 1f));

        float sample = DspTestHelpers.ReadAll(mixer, 2)[0];

        Assert.Equal(AudioMath.SoftLimit(1.4f), sample, "Mixer should soft-limit the summed signal.");
        Assert.True(sample < 1f);
        Assert.True(sample > 0.92f);
    }

    [Test]
    public static void Mixer_AppliesVoiceEffectToMicrophoneOnly()
    {
        SignalSampleProvider system = SignalSampleProvider.Constant(48_000, 2, 0.25f);
        SignalSampleProvider microphone = SignalSampleProvider.Constant(48_000, 1, 0.5f);
        AudioMixer mixer = CreateMixer(system, microphone, out _);
        mixer.UpdateRuntime(
            CreateRuntime(systemOn: true, systemGain: 1f, microphoneOn: true, microphoneGain: 1f, voiceOn: true) with
            {
                VoiceParameters = new VoiceParameters { RingHz = 40f, RingMix = 1f },
            });

        float[] output = DspTestHelpers.ReadAll(mixer, 4800);
        float[] tail = output.AsSpan(2400).ToArray();

        // System stays constant at 0.25; microphone ring-modulates around zero.
        Assert.True(tail.Min() < 0.25f - 0.15f, "Mic modulation should be visible in the mix.");
        Assert.True(tail.Max() > 0.25f + 0.15f);
        Assert.Finite(output);
    }

    [Test]
    public static void MixWaveProvider_AlwaysFillsRequestedBytes()
    {
        AudioMixer mixer = CreateMixer(
            SignalSampleProvider.Constant(48_000, 2, 0.1f),
            SignalSampleProvider.Constant(48_000, 1, 0f),
            out _);
        mixer.UpdateRuntime(CreateRuntime(systemOn: true, systemGain: 1f, microphoneOn: false, microphoneGain: 0f));
        MixWaveProvider provider = new(mixer);
        byte[] buffer = new byte[960 * sizeof(float) + 3];
        Array.Fill(buffer, (byte)0xAA);

        int read = provider.Read(buffer);

        Assert.Equal(buffer.Length, read);
        Assert.Equal(48_000, provider.WaveFormat.SampleRate);
        Assert.Equal(2, provider.WaveFormat.Channels);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, provider.WaveFormat.Encoding);
        Assert.Near(0.1d, BitConverter.ToSingle(buffer, 0), 1e-5d);
        Assert.Equal((byte)0, buffer[^1], "Trailing bytes should be zeroed.");
    }

    [Test]
    public static void DeviceHints_RecogniseCommonVirtualCables()
    {
        Assert.True(DeviceService.IsLikelyVirtual("CABLE Input (VB-Audio Virtual Cable)"));
        Assert.True(DeviceService.IsLikelyVirtual("VoiceMeeter Input (VB-Audio VoiceMeeter VAIO)"));
        Assert.True(DeviceService.IsLikelyVirtual("Line 1 (Virtual Audio Cable)"));
        Assert.False(DeviceService.IsLikelyVirtual("扬声器 (Realtek(R) Audio)"));
        Assert.Equal("CABLE Output", DeviceService.GetPairedCaptureHint("CABLE Input (VB-Audio Virtual Cable)"));
        Assert.Equal("VoiceMeeter Aux Output", DeviceService.GetPairedCaptureHint("VoiceMeeter Aux Input (VB-Audio VoiceMeeter AUX VAIO)"));
        Assert.Equal("VoiceMeeter Output", DeviceService.GetPairedCaptureHint("VoiceMeeter Input (VB-Audio VoiceMeeter VAIO)"));
        Assert.Null(DeviceService.GetPairedCaptureHint("扬声器 (Realtek(R) Audio)"));
    }

    [Test]
    public static void AudioEngine_ApplicationCaptureWithoutProcessFailsFast()
    {
        using AudioEngine engine = new();
        AudioEngineException? caught = null;
        try
        {
            engine.StartAsync(
                    new AudioEngineOptions(
                        "unused-output",
                        null,
                        null,
                        30,
                        SystemAudioCaptureMode.Application,
                        SystemProcessId: null),
                    RuntimeAudioSettings.Default)
                .GetAwaiter()
                .GetResult();
        }
        catch (AudioEngineException exception)
        {
            caught = exception;
        }

        Assert.True(caught is not null, "Application capture without a process ID should fail before touching devices.");
        Assert.True(caught!.Message.Contains("应用"), "Error should point the user at selecting an application.");
    }

    private static AudioMixer CreateMixer(
        SignalSampleProvider system,
        SignalSampleProvider microphone,
        out VoiceFxSampleProvider voiceFx)
    {
        voiceFx = new VoiceFxSampleProvider(microphone);
        return new AudioMixer(system, voiceFx);
    }

    private static RuntimeAudioSettings CreateRuntime(
        bool systemOn,
        float systemGain,
        bool microphoneOn,
        float microphoneGain,
        bool voiceOn = false,
        float masterGain = 1f)
    {
        return new RuntimeAudioSettings(
            SystemEnabled: systemOn,
            SystemGain: systemGain,
            MicrophoneEnabled: microphoneOn,
            MicrophoneGain: microphoneGain,
            VoiceChangerEnabled: voiceOn,
            VoiceParameters: VoiceParameters.Dry,
            MasterGain: masterGain);
    }
}
