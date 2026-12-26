using NAudio.Wave;

namespace Gvfg.Core.Tests;

/// <summary>A deterministic sample source for DSP tests.</summary>
internal sealed class SignalSampleProvider : ISampleProvider
{
    private Func<int, float> _generator;
    private int _sampleIndex;

    public SignalSampleProvider(int sampleRate, int channels, Func<int, float> generator)
    {
        _generator = generator;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
    }

    public WaveFormat WaveFormat { get; }

    public int SamplesRequested { get; private set; }

    public int Read(Span<float> buffer)
    {
        for (int i = 0; i < buffer.Length; i++)
        {
            buffer[i] = _generator(_sampleIndex++);
        }

        SamplesRequested += buffer.Length;
        return buffer.Length;
    }

    public static SignalSampleProvider Constant(int sampleRate, int channels, float value) =>
        new(sampleRate, channels, _ => value);

    public static SignalSampleProvider Sine(int sampleRate, int channels, float amplitude, float frequencyHz, float phase = 0f)
    {
        double twoPi = 2d * Math.PI;
        int frame = 0;
        return new SignalSampleProvider(sampleRate, channels, _ =>
        {
            int currentFrame = frame++;
            double t = currentFrame / (double)(sampleRate * channels);
            float value = amplitude * (float)Math.Sin(twoPi * frequencyHz * t + phase);
            return channels == 1 ? value : (currentFrame % channels == 0 ? value : value * 0.5f);
        });
    }
}

internal static class DspTestHelpers
{
    public static float[] ReadAll(ISampleProvider provider, int sampleCount, int blockSize = 960)
    {
        float[] result = new float[sampleCount];
        int written = 0;
        while (written < sampleCount)
        {
            int wanted = Math.Min(blockSize, sampleCount - written);
            int read = provider.Read(result.AsSpan(written, wanted));
            if (read <= 0)
            {
                break;
            }

            written += read;
        }

        return result;
    }

    public static double Rms(ReadOnlySpan<float> samples, int start = 0)
    {
        double sum = 0d;
        for (int i = start; i < samples.Length; i++)
        {
            sum += samples[i] * (double)samples[i];
        }

        return Math.Sqrt(sum / Math.Max(1, samples.Length - start));
    }

    public static double DominantFrequency(ReadOnlySpan<float> samples, int sampleRate, double minHz, double maxHz, double stepHz = 5d)
    {
        double bestPower = -1d;
        double bestFrequency = 0d;

        for (double frequency = minHz; frequency <= maxHz; frequency += stepHz)
        {
            double real = 0d;
            double imaginary = 0d;
            double omega = 2d * Math.PI * frequency / sampleRate;

            for (int i = 0; i < samples.Length; i++)
            {
                double angle = omega * i;
                real += samples[i] * Math.Cos(angle);
                imaginary -= samples[i] * Math.Sin(angle);
            }

            double power = real * real + imaginary * imaginary;
            if (power > bestPower)
            {
                bestPower = power;
                bestFrequency = frequency;
            }
        }

        return bestFrequency;
    }
}
