using NAudio.Wave;

namespace Gvfg.Audio;

/// <summary>Maps any input channel count to stereo (mono is duplicated, first two channels are kept otherwise).</summary>
internal sealed class ChannelMapSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _inputChannels;
    private float[] _scratch = [];

    public ChannelMapSampleProvider(ISampleProvider source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _inputChannels = source.WaveFormat.Channels;
        if (_inputChannels < 1)
        {
            throw new ArgumentException("Source must have at least one channel.", nameof(source));
        }

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(float[] buffer, int offset, int count)
    {
        if (_inputChannels == 2)
        {
            return _source.Read(buffer, offset, count);
        }

        int framesWanted = count / 2;
        int framesDone = 0;

        while (framesDone < framesWanted)
        {
            int framesLeft = framesWanted - framesDone;
            int samplesNeeded = framesLeft * _inputChannels;
            if (_scratch.Length < samplesNeeded)
            {
                _scratch = new float[samplesNeeded];
            }

            int read = _source.Read(_scratch, 0, samplesNeeded);
            int frames = read / _inputChannels;
            if (frames == 0)
            {
                break;
            }

            for (int frame = 0; frame < frames; frame++)
            {
                int destination = offset + (framesDone + frame) * 2;
                if (_inputChannels == 1)
                {
                    float value = _scratch[frame];
                    buffer[destination] = value;
                    buffer[destination + 1] = value;
                }
                else
                {
                    int source = frame * _inputChannels;
                    buffer[destination] = _scratch[source];
                    buffer[destination + 1] = _scratch[source + 1];
                }
            }

            framesDone += frames;
        }

        return framesDone * 2;
    }
}
