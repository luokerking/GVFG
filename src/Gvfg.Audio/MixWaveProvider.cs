using System.Buffers;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace Gvfg.Audio;

/// <summary>Byte-oriented adapter handed to <see cref="WasapiPlayer"/>; always fills the requested span.</summary>
internal sealed class MixWaveProvider : IWaveProvider
{
    private const int BytesPerFrame = sizeof(float) * 2;
    private readonly AudioMixer _mixer;

    public MixWaveProvider(AudioMixer mixer) => _mixer = mixer;

    public WaveFormat WaveFormat => _mixer.WaveFormat;

    public int Read(Span<byte> buffer)
    {
        int frames = buffer.Length / BytesPerFrame;
        int samples = frames * 2;
        int bytes = samples * sizeof(float);

        if (frames > 0)
        {
            float[] scratch = ArrayPool<float>.Shared.Rent(samples);
            try
            {
                _mixer.Read(scratch.AsSpan(0, samples));
                MemoryMarshal.AsBytes(scratch.AsSpan(0, samples)).CopyTo(buffer);
            }
            finally
            {
                ArrayPool<float>.Shared.Return(scratch);
            }
        }

        if (buffer.Length > bytes)
        {
            buffer[bytes..].Clear();
        }

        return buffer.Length;
    }
}
