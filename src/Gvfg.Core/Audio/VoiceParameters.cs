namespace Gvfg.Core.Audio;

/// <summary>
/// Immutable description of the complete microphone voice effect chain.
/// Zero / neutral values mean "leave this stage bypassed".
/// </summary>
public sealed record VoiceParameters
{
    public static VoiceParameters Dry { get; } = new();

    /// <summary>Pitch shift in semitones, -12..+12. Zero bypasses the pitch shifter.</summary>
    public float PitchSemitones { get; init; }

    /// <summary>High-pass cutoff in Hz. Zero bypasses the filter.</summary>
    public float LowCutHz { get; init; }

    /// <summary>Low-pass cutoff in Hz. Zero bypasses the filter.</summary>
    public float HighCutHz { get; init; }

    /// <summary>Low-shelf gain in dB (220 Hz).</summary>
    public float LowShelfDb { get; init; }

    /// <summary>High-shelf gain in dB (3.5 kHz).</summary>
    public float HighShelfDb { get; init; }

    /// <summary>Soft saturation amount, 0..1.</summary>
    public float Drive { get; init; }

    /// <summary>Ring-modulator frequency in Hz. Only active when <see cref="RingMix"/> is positive.</summary>
    public float RingHz { get; init; }

    /// <summary>Ring-modulator blend, 0..1.</summary>
    public float RingMix { get; init; }

    /// <summary>Additive echo level, 0..0.8.</summary>
    public float EchoMix { get; init; }

    public float EchoDelayMs { get; init; } = 120f;

    /// <summary>Echo regeneration, 0..0.75.</summary>
    public float EchoFeedback { get; init; }

    /// <summary>Final voice gain in dB.</summary>
    public float OutputGainDb { get; init; }

    public bool IsTransparent =>
        MathF.Abs(PitchSemitones) < 0.01f &&
        LowCutHz <= 0.01f &&
        HighCutHz <= 0.01f &&
        MathF.Abs(LowShelfDb) < 0.01f &&
        MathF.Abs(HighShelfDb) < 0.01f &&
        Drive < 0.0001f &&
        (RingMix < 0.0001f || MathF.Abs(RingHz) < 0.01f) &&
        EchoMix < 0.0001f &&
        MathF.Abs(OutputGainDb) < 0.01f;

    /// <summary>Returns a new parameter set with user micro-adjustments applied and clamped.</summary>
    public VoiceParameters ApplyTuning(VoiceTuning tuning)
    {
        if (tuning.IsNeutral)
        {
            return this;
        }

        return this with
        {
            PitchSemitones = Math.Clamp(PitchSemitones + tuning.PitchOffset, -12f, 12f),
            LowShelfDb = Math.Clamp(LowShelfDb + tuning.WarmthOffset, -12f, 12f),
            HighShelfDb = Math.Clamp(HighShelfDb - tuning.WarmthOffset * 0.6f, -12f, 12f),
            EchoMix = Math.Clamp(EchoMix + tuning.EchoOffset, 0f, 0.8f),
            Drive = Math.Clamp(Drive + tuning.DriveOffset, 0f, 1f),
        };
    }
}

/// <summary>Optional user offsets layered on top of the selected preset.</summary>
public sealed record VoiceTuning(
    float PitchOffset = 0f,
    float WarmthOffset = 0f,
    float EchoOffset = 0f,
    float DriveOffset = 0f)
{
    public static VoiceTuning None { get; } = new();

    public bool IsNeutral =>
        MathF.Abs(PitchOffset) < 0.001f &&
        MathF.Abs(WarmthOffset) < 0.001f &&
        MathF.Abs(EchoOffset) < 0.001f &&
        MathF.Abs(DriveOffset) < 0.001f;
}
