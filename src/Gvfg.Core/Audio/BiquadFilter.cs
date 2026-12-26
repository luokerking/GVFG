namespace Gvfg.Core.Audio;

/// <summary>
/// A small RBJ-cookbook biquad filter, implemented in double precision and processed
/// in transposed direct form II. One instance is intentionally single-threaded.
/// </summary>
public sealed class BiquadFilter
{
    private double _b0 = 1d;
    private double _b1;
    private double _b2;
    private double _a1;
    private double _a2;
    private double _z1;
    private double _z2;

    public bool Enabled { get; private set; }

    public void SetBypass()
    {
        _b0 = 1d;
        _b1 = 0d;
        _b2 = 0d;
        _a1 = 0d;
        _a2 = 0d;
        _z1 = 0d;
        _z2 = 0d;
        Enabled = false;
    }

    public void SetLowPass(double sampleRate, double cutoffHz, double q = 0.7071067811865476)
    {
        if (!IsValidCutoff(sampleRate, cutoffHz))
        {
            SetBypass();
            return;
        }

        double w0 = 2d * Math.PI * cutoffHz / sampleRate;
        double cos = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2d * Math.Max(q, 0.01d));
        SetCoefficients(
            (1d - cos) / 2d,
            1d - cos,
            (1d - cos) / 2d,
            1d + alpha,
            -2d * cos,
            1d - alpha);
    }

    public void SetHighPass(double sampleRate, double cutoffHz, double q = 0.7071067811865476)
    {
        if (!IsValidCutoff(sampleRate, cutoffHz))
        {
            SetBypass();
            return;
        }

        double w0 = 2d * Math.PI * cutoffHz / sampleRate;
        double cos = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2d * Math.Max(q, 0.01d));
        SetCoefficients(
            (1d + cos) / 2d,
            -(1d + cos),
            (1d + cos) / 2d,
            1d + alpha,
            -2d * cos,
            1d - alpha);
    }

    public void SetLowShelf(double sampleRate, double frequencyHz, double gainDb, double slope = 1d)
    {
        if (!IsValidCutoff(sampleRate, frequencyHz) || Math.Abs(gainDb) < 0.001d)
        {
            SetBypass();
            return;
        }

        double a = Math.Pow(10d, gainDb / 40d);
        double w0 = 2d * Math.PI * frequencyHz / sampleRate;
        double cos = Math.Cos(w0);
        double sin = Math.Sin(w0);
        double alpha = sin / 2d * Math.Sqrt((a + 1d / a) * (1d / Math.Max(slope, 0.01d) - 1d) + 2d);
        double twoSqrtAAlpha = 2d * Math.Sqrt(a) * alpha;

        SetCoefficients(
            a * ((a + 1d) - (a - 1d) * cos + twoSqrtAAlpha),
            2d * a * ((a - 1d) - (a + 1d) * cos),
            a * ((a + 1d) - (a - 1d) * cos - twoSqrtAAlpha),
            (a + 1d) + (a - 1d) * cos + twoSqrtAAlpha,
            -2d * ((a - 1d) + (a + 1d) * cos),
            (a + 1d) + (a - 1d) * cos - twoSqrtAAlpha);
    }

    public void SetHighShelf(double sampleRate, double frequencyHz, double gainDb, double slope = 1d)
    {
        if (!IsValidCutoff(sampleRate, frequencyHz) || Math.Abs(gainDb) < 0.001d)
        {
            SetBypass();
            return;
        }

        double a = Math.Pow(10d, gainDb / 40d);
        double w0 = 2d * Math.PI * frequencyHz / sampleRate;
        double cos = Math.Cos(w0);
        double sin = Math.Sin(w0);
        double alpha = sin / 2d * Math.Sqrt((a + 1d / a) * (1d / Math.Max(slope, 0.01d) - 1d) + 2d);
        double twoSqrtAAlpha = 2d * Math.Sqrt(a) * alpha;

        SetCoefficients(
            a * ((a + 1d) + (a - 1d) * cos + twoSqrtAAlpha),
            -2d * a * ((a - 1d) + (a + 1d) * cos),
            a * ((a + 1d) + (a - 1d) * cos - twoSqrtAAlpha),
            (a + 1d) - (a - 1d) * cos + twoSqrtAAlpha,
            2d * ((a - 1d) - (a + 1d) * cos),
            (a + 1d) - (a - 1d) * cos - twoSqrtAAlpha);
    }

    public float Process(float sample) => (float)Process((double)sample);

    public double Process(double sample)
    {
        if (!Enabled)
        {
            return sample;
        }

        double output = _b0 * sample + _z1;
        _z1 = _b1 * sample - _a1 * output + _z2;
        _z2 = _b2 * sample - _a2 * output;

        if (!double.IsFinite(output) || Math.Abs(output) > 1e6d)
        {
            _z1 = 0d;
            _z2 = 0d;
            return 0d;
        }

        return output;
    }

    private static bool IsValidCutoff(double sampleRate, double cutoffHz) =>
        sampleRate > 0d &&
        cutoffHz > 0d &&
        cutoffHz < sampleRate * 0.49d;

    private void SetCoefficients(double b0, double b1, double b2, double a0, double a1, double a2)
    {
        if (Math.Abs(a0) < 1e-12d)
        {
            SetBypass();
            return;
        }

        _b0 = b0 / a0;
        _b1 = b1 / a0;
        _b2 = b2 / a0;
        _a1 = a1 / a0;
        _a2 = a2 / a0;
        _z1 = 0d;
        _z2 = 0d;
        Enabled = true;
    }
}
