using System.Buffers;
using NAudio.Wave;

namespace Gvfg.Audio;

/// <summary>Byte-oriented adapter handed to WasapiOut; always fills the requested buffer.</summary>
internal sealed class MixWaveProvider : IWaveProvider
{
    private const int BytesPerFrame = sizeof(float) * 2;
    private readonly AudioMixer _mixer;

    public MixWaveProvider(AudioMixer mixer) => _mixer = mixer;

    public WaveFormat WaveFormat => _mixer.WaveFormat;

    public int Read(byte[] buffer, int offset, int count)
    {
        int frames = count / BytesPerFrame;
        int samples = frames * 2;
        int bytes = samples * sizeof(float);

        if (frames > 0)
        {
            float[] scratch = ArrayPool<float>.Shared.Rent(samples);
            try
            {
                _mixer.Read(scratch, 0, samples);
                Buffer.BlockCopy(scratch, 0, buffer, offset, bytes);
            }
            finally
            {
                ArrayPool<float>.Shared.Return(scratch);
            }
        }

        if (count > bytes)
        {
            Array.Clear(buffer, offset + bytes, count - bytes);
        }

        return count;
    }
}
