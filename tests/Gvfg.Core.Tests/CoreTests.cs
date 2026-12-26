using Gvfg.Core.Audio;

namespace Gvfg.Core.Tests;

internal static class CoreTests
{
    [Test]
    public static void AudioMath_SemitoneRatiosAreCorrect()
    {
        Assert.Near(2d, AudioMath.SemitonesToRatio(12f), 1e-5d);
        Assert.Near(0.5d, AudioMath.SemitonesToRatio(-12f), 1e-5d);
        Assert.Near(1d, AudioMath.SemitonesToRatio(0f), 1e-7d);
    }

    [Test]
    public static void AudioMath_MeterUnitUsesSixtyDbRange()
    {
        Assert.Equal(0f, AudioMath.ToMeterUnit(0f));
        Assert.Near(1d, AudioMath.ToMeterUnit(1f), 1e-5d);
        Assert.Near(0.5d, AudioMath.ToMeterUnit(AudioMath.DbToLinear(-30f)), 1e-4d);
        Assert.Near(0d, AudioMath.ToMeterUnit(1e-6f), 1e-5d);
    }

    [Test]
    public static void AudioMath_SoftLimitIsTransparentBelowThresholdAndNeverExceedsOne()
    {
        Assert.Equal(0.5f, AudioMath.SoftLimit(0.5f));
        Assert.Equal(-0.5f, AudioMath.SoftLimit(-0.5f));
        Assert.Equal(0.92f, AudioMath.SoftLimit(0.92f), "Threshold should pass unchanged.");
        Assert.Equal(0f, AudioMath.SoftLimit(float.NaN));

        float previous = 0.92f;
        foreach (float input in new[] { 0.95f, 1f, 2f, 10f, 1000f })
        {
            float output = AudioMath.SoftLimit(input);
            Assert.True(output >= previous, "Limiter should be monotonic.");
            Assert.True(output < 1f, "Limiter should stay below full scale.");
            previous = output;
        }

        Assert.Near(-AudioMath.SoftLimit(2f), AudioMath.SoftLimit(-2f), 1e-6d);
    }

    [Test]
    public static void Presets_AreWellFormedAndUnique()
    {
        IReadOnlyList<VoicePreset> presets = VoicePresetCatalog.All;
        Assert.True(presets.Count >= 6);
        Assert.Equal(presets.Count, presets.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(presets.Count, presets.Select(p => p.Name).Distinct().Count());

        foreach (VoicePreset preset in presets)
        {
            Assert.False(string.IsNullOrWhiteSpace(preset.Id));
            Assert.False(string.IsNullOrWhiteSpace(preset.Name));
            Assert.False(string.IsNullOrWhiteSpace(preset.Tagline));
            Assert.False(string.IsNullOrWhiteSpace(preset.Glyph));
            Assert.True(preset.AccentHex.StartsWith('#'), $"{preset.Id} needs a hex accent.");
            Assert.True(preset.Parameters.PitchSemitones is >= -12f and <= 12f);
            Assert.True(preset.Parameters.EchoMix is >= 0f and <= 0.8f);
            Assert.True(preset.Parameters.EchoFeedback is >= 0f and <= 0.75f);
        }

        Assert.True(VoicePresetCatalog.GetOrDefault("original").IsDry);
        Assert.Equal("original", VoicePresetCatalog.GetOrDefault("does-not-exist").Id);
        Assert.Equal("minion", VoicePresetCatalog.GetOrDefault("MINION").Id);
        Assert.False(VoicePresetCatalog.GetOrDefault("robot").IsDry);
    }

    [Test]
    public static void Presets_NextCyclesAndWraps()
    {
        VoicePreset current = VoicePresetCatalog.GetOrDefault("original");
        for (int i = 0; i < VoicePresetCatalog.All.Count; i++)
        {
            VoicePreset next = VoicePresetCatalog.Next(current.Id);
            Assert.True(VoicePresetCatalog.TryGet(next.Id, out _));
            current = next;
        }

        Assert.Equal("original", current.Id, "Cycling through every preset should wrap to the start.");
    }

    [Test]
    public static void Tuning_AppliesOffsetsAndClamps()
    {
        VoicePreset minion = VoicePresetCatalog.GetOrDefault("minion");
        VoiceParameters tuned = minion.Parameters.ApplyTuning(new VoiceTuning(PitchOffset: 10f, WarmthOffset: 9f, EchoOffset: 0.5f, DriveOffset: 0.5f));

        Assert.Equal(12f, tuned.PitchSemitones);
        Assert.Equal(9f, tuned.LowShelfDb);
        Assert.Equal(HighShelf(minion.Parameters) - 5.4f, tuned.HighShelfDb, "Warmth should reduce the high shelf by 60%.");
        Assert.Equal(0.5f, tuned.EchoMix);
        Assert.Equal(0.58f, tuned.Drive, "Drive should stay within its 0..1 range.");
        Assert.True(minion.Parameters.ApplyTuning(VoiceTuning.None) == minion.Parameters);
    }

    [Test]
    public static void Parameters_TransparencyDetection()
    {
        Assert.True(VoiceParameters.Dry.IsTransparent);
        Assert.False((VoiceParameters.Dry with { PitchSemitones = 0.1f }).IsTransparent);
        Assert.False((VoiceParameters.Dry with { EchoMix = 0.1f }).IsTransparent);
        Assert.False((VoiceParameters.Dry with { OutputGainDb = 1f }).IsTransparent);
        Assert.True((VoiceParameters.Dry with { EchoMix = 0.3f, EchoDelayMs = 100f }).ApplyTuning(new VoiceTuning(EchoOffset: -0.3f)).IsTransparent);
    }

    private static float HighShelf(VoiceParameters parameters) => parameters.HighShelfDb;
}
