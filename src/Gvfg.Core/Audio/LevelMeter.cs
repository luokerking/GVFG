namespace Gvfg.Core.Audio;

/// <summary>
/// A lock-protected RMS / peak meter with fast attack and slow release. Audio threads call
/// <see cref="Add"/> (or <see cref="AddMono"/>); the UI thread polls <see cref="Rms"/> and <see cref="Peak"/>.
/// </summary>
public sealed class LevelMeter
{
    private readonly object _gate = new();
    private float _smoothedRms;
    private float _smoothedPeak;

    public float Rms
    {
        get
        {
            lock (_gate)
            {
                return _smoothedRms;
            }
        }
    }

    public float Peak
    {
        get
        {
            lock (_gate)
            {
                return _smoothedPeak;
            }
        }
    }

    /// <summary>Measures interleaved samples (any channel count) multiplied by <paramref name="gain"/>.</summary>
    public void Add(ReadOnlySpan<float> samples, float gain = 1f)
    {
        if (samples.IsEmpty)
        {
            Decay();
            return;
        }

        double sumOfSquares = 0d;
        float peak = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float value = samples[i] * gain;
            if (!float.IsFinite(value))
            {
                continue;
            }

            sumOfSquares += value * value;
            float magnitude = MathF.Abs(value);
            if (magnitude > peak)
            {
                peak = magnitude;
            }
        }

        Submit((float)Math.Sqrt(sumOfSquares / samples.Length), peak);
    }

    /// <summary>Measures a mono block. RMS is channel-count independent, so this is exact for meters.</summary>
    public void AddMono(ReadOnlySpan<float> samples, float gain = 1f)
    {
        if (samples.IsEmpty)
        {
            Decay();
            return;
        }

        double sumOfSquares = 0d;
        float peak = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float value = samples[i] * gain;
            if (!float.IsFinite(value))
            {
                continue;
            }

            sumOfSquares += value * value;
            float magnitude = MathF.Abs(value);
            if (magnitude > peak)
            {
                peak = magnitude;
            }
        }

        Submit((float)Math.Sqrt(sumOfSquares / samples.Length), peak);
    }

    /// <summary>Feeds one silent block so the meter releases while the engine is idle.</summary>
    public void Decay() => Submit(0f, 0f);

    public void Reset()
    {
        lock (_gate)
        {
            _smoothedRms = 0f;
            _smoothedPeak = 0f;
        }
    }

    private void Submit(float rms, float peak)
    {
        lock (_gate)
        {
            float rmsCoefficient = rms >= _smoothedRms ? 0.55f : 0.12f;
            float peakCoefficient = peak >= _smoothedPeak ? 0.70f : 0.08f;
            _smoothedRms += (rms - _smoothedRms) * rmsCoefficient;
            _smoothedPeak += (peak - _smoothedPeak) * peakCoefficient;

            if (_smoothedRms < 1e-6f)
            {
                _smoothedRms = 0f;
            }

            if (_smoothedPeak < 1e-6f)
            {
                _smoothedPeak = 0f;
            }
        }
    }
}
