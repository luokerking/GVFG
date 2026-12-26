using Gvfg.Core.Audio;

namespace Gvfg.Core.Tests;

internal static class DspTests
{
    private const int Rate = 48_000;

    [Test]
    public static void Biquad_HighPassAttenuatesLowFrequencies()
    {
        const float lowHz = 100f;
        const float highHz = 5000f;
        BiquadFilter filter = new();
        filter.SetHighPass(Rate, 1000d);
        float low = SteadyStateRms(filter, lowHz);

        filter.SetHighPass(Rate, 1000d);
        float high = SteadyStateRms(filter, highHz);

        Assert.True(low < 0.02f, $"100 Hz should be strongly attenuated, got RMS {low}.");
        Assert.True(high > 0.30f, $"5 kHz should pass mostly intact, got RMS {high}.");
        Assert.True(high > low * 20f);
    }

    [Test]
    public static void Biquad_LowPassAttenuatesHighFrequencies()
    {
        BiquadFilter filter = new();
        filter.SetLowPass(Rate, 3000d);
        float low = SteadyStateRms(filter, 300f);

        filter.SetLowPass(Rate, 3000d);
        float high = SteadyStateRms(filter, 12000f);

        Assert.True(low > 0.30f, $"300 Hz should pass, got {low}.");
        Assert.True(high < 0.1f, $"12 kHz should be attenuated, got {high}.");
    }

    [Test]
    public static void Biquad_ShelvesAndBypassBehavePredictably()
    {
        BiquadFilter filter = new();
        filter.SetBypass();
        Assert.False(filter.Enabled);
        Assert.Equal(0.123f, filter.Process(0.123f));

        filter.SetLowShelf(Rate, 220d, 6d);
        float boosted = SteadyStateRms(filter, 100f);
        Assert.True(boosted > 0.65f, $"Low shelf +6 dB should amplify 100 Hz, got {boosted}.");

        filter.SetHighShelf(Rate, 3500d, -9d);
        float cut = SteadyStateRms(filter, 8000f);
        Assert.True(cut < 0.45f, $"High shelf -9 dB should cut 8 kHz, got {cut}.");
    }

    [Test]
    public static void VoiceFx_DisabledIsSampleTransparent()
    {
        float[] expected = Enumerable.Range(0, 4000).Select(i => MathF.Sin(i * 0.07f) * 0.4f).ToArray();
        SignalSampleProvider source = new(Rate, 1, i => i < expected.Length ? expected[i] : 0f);
        using VoiceFxHarness harness = new(source);
        harness.Fx.Configure(VoiceParameters.Dry, enabled: false);

        float[] actual = DspTestHelpers.ReadAll(harness.Fx, expected.Length);

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], $"Bypass changed sample {i}.");
        }
    }

    [Test]
    public static void VoiceFx_OriginalPresetWithNoTuningIsBypassedEvenWhenEnabled()
    {
        SignalSampleProvider source = SignalSampleProvider.Constant(Rate, 1, 0.25f);
        using VoiceFxHarness harness = new(source);
        VoicePreset original = VoicePresetCatalog.GetOrDefault(VoicePresetCatalog.OriginalId);
        harness.Fx.Configure(original.Parameters, enabled: true);

        float[] output = DspTestHelpers.ReadAll(harness.Fx, 480);

        Assert.Equal(0.25f, output[0]);
        Assert.Equal(0.25f, output[^1]);
        Assert.False(harness.Fx.IsEngaged);
    }

    [Test]
    public static void VoiceFx_CanBeEnabledAndDisabledAtRuntime()
    {
        SignalSampleProvider source = SignalSampleProvider.Constant(Rate, 1, 0.25f);
        using VoiceFxHarness harness = new(source);

        harness.Fx.Configure(new VoiceParameters { EchoMix = 0.5f, EchoDelayMs = 10f }, enabled: true);
        float[] active = DspTestHelpers.ReadAll(harness.Fx, 4800);
        Assert.True(harness.Fx.IsEngaged);
        Assert.Finite(active);

        harness.Fx.Configure(VoiceParameters.Dry, enabled: false);
        float[] bypassed = DspTestHelpers.ReadAll(harness.Fx, 480);
        Assert.False(harness.Fx.IsEngaged);
        Assert.Equal(0.25f, bypassed[0]);
        Assert.Equal(0.25f, bypassed[^1]);
    }

    [Test]
    public static void VoiceFx_EchoAppearsAtConfiguredDelay()
    {
        const int delaySamples = 480;
        SignalSampleProvider source = new(Rate, 1, i => i == 0 ? 1f : 0f);
        using VoiceFxHarness harness = new(source);
        harness.Fx.Configure(
            new VoiceParameters { EchoMix = 0.5f, EchoDelayMs = 10f, EchoFeedback = 0f, LowCutHz = 0f },
            enabled: true);

        float[] output = DspTestHelpers.ReadAll(harness.Fx, 2000);

        Assert.Near(1d, output[0], 1e-4d, "Dry impulse should be present immediately.");
        Assert.Near(0d, output[delaySamples - 1], 1e-4d, "No echo should arrive before the delay.");
        Assert.Near(0.5d, output[delaySamples], 1e-3d, "Echo should arrive after 10 ms.");
        Assert.Near(0d, output[delaySamples + 1], 1e-4d, "Zero feedback should not repeat the echo.");
    }

    [Test]
    public static void VoiceFx_PitchShiftMovesTheFundamental()
    {
        SignalSampleProvider source = SignalSampleProvider.Sine(Rate, 1, 0.4f, 440f);
        using VoiceFxHarness harness = new(source);
        harness.Fx.Configure(new VoiceParameters { PitchSemitones = 12f }, enabled: true);

        float[] output = DspTestHelpers.ReadAll(harness.Fx, Rate);
        float[] settled = output.AsSpan(16_000, 24_000).ToArray();
        double dominant = DspTestHelpers.DominantFrequency(settled, Rate, 300d, 1400d, 4d);

        Assert.Near(880d, dominant, 16d, "One octave up should turn 440 Hz into 880 Hz.");
        Assert.True(DspTestHelpers.Rms(settled) > 0.05d, "Pitch-shifted output should not be silent.");
        Assert.Finite(output);
    }

    [Test]
    public static void VoiceFx_RingModulatorAppliesWhenMixed()
    {
        SignalSampleProvider source = SignalSampleProvider.Constant(Rate, 1, 0.5f);
        using VoiceFxHarness harness = new(source);
        harness.Fx.Configure(new VoiceParameters { RingHz = 40f, RingMix = 1f }, enabled: true);

        float[] output = DspTestHelpers.ReadAll(harness.Fx, 4800);
        double rms = DspTestHelpers.Rms(output, 480);

        Assert.Near(0.5d / Math.Sqrt(2d), rms, 0.02d);
        Assert.True(output.AsSpan(480).ToArray().Min() < -0.3f);
        Assert.True(output.AsSpan(480).ToArray().Max() > 0.3f);
    }

    [Test]
    public static void VoiceFx_DriveSaturatesAndStaysBounded()
    {
        SignalSampleProvider source = SignalSampleProvider.Sine(Rate, 1, 1f, 220f);
        using VoiceFxHarness harness = new(source);
        harness.Fx.Configure(new VoiceParameters { Drive = 0.8f, OutputGainDb = -3f }, enabled: true);

        float[] output = DspTestHelpers.ReadAll(harness.Fx, 9600);
        Assert.Finite(output);
        Assert.True(output.Max() <= 1.01f);
        Assert.True(output.Min() >= -1.01f);
        Assert.True(output.Max() > 0.3f);
    }

    [Test]
    public static void VoiceFx_RejectsStereoSource()
    {
        SignalSampleProvider stereo = SignalSampleProvider.Constant(Rate, 2, 0f);
        Assert.Throws<ArgumentException>(() => _ = new VoiceFxSampleProvider(stereo));
    }

    private static float SteadyStateRms(BiquadFilter filter, float frequencyHz)
    {
        int total = Rate / 2;
        float[] output = new float[total];
        for (int i = 0; i < total; i++)
        {
            float sample = 0.5f * MathF.Sin(2f * MathF.PI * frequencyHz * i / Rate);
            output[i] = filter.Process(sample);
        }

        return (float)DspTestHelpers.Rms(output, total / 4);
    }

    private sealed class VoiceFxHarness : IDisposable
    {
        public VoiceFxHarness(SignalSampleProvider source)
        {
            Fx = new VoiceFxSampleProvider(source);
        }

        public VoiceFxSampleProvider Fx { get; }

        public void Dispose()
        {
        }
    }
}
