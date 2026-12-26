namespace Gvfg.Core.Audio;

/// <summary>Small, dependency-free helpers shared by the audio path and its tests.</summary>
public static class AudioMath
{
    private const float SilenceDb = -60f;

    public static float DbToLinear(float decibels) => MathF.Pow(10f, decibels / 20f);

    public static float LinearToDb(float linear) => 20f * MathF.Log10(MathF.Max(linear, 1e-9f));

    public static float SemitonesToRatio(float semitones) => MathF.Pow(2f, semitones / 12f);

    /// <summary>Maps an RMS value to a 0..1 meter value, with -60 dBFS as zero.</summary>
    public static float ToMeterUnit(float rms)
    {
        if (rms <= 1e-7f)
        {
            return 0f;
        }

        return Math.Clamp((LinearToDb(rms) - SilenceDb) / -SilenceDb, 0f, 1f);
    }

    /// <summary>
    /// A transparent soft-knee limiter. Samples below -0.8 dBFS pass through unchanged;
    /// hotter samples are smoothly compressed towards, but never past, full scale.
    /// </summary>
    public static float SoftLimit(float sample)
    {
        const float threshold = 0.92f;
        const float ceiling = 0.999f;

        if (!float.IsFinite(sample))
        {
            return 0f;
        }

        float magnitude = MathF.Abs(sample);
        if (magnitude <= threshold)
        {
            return sample;
        }

        float over = (magnitude - threshold) / (ceiling - threshold);
        float limited = threshold + (ceiling - threshold) * MathF.Tanh(over);
        return MathF.CopySign(limited, sample);
    }
}
