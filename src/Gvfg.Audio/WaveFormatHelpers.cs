using NAudio.Wave;

namespace Gvfg.Audio;

internal static class WaveFormatHelpers
{
    private static readonly Guid FloatSubType = new("00000003-0000-0010-8000-00aa00389b71");
    private static readonly Guid PcmSubType = new("00000001-0000-0010-8000-00aa00389b71");

    /// <summary>
    /// Converts WAVE_FORMAT_EXTENSIBLE into a plain PCM / IEEE-float WaveFormat that
    /// NAudio's sample-provider conversions understand. Raw sample bytes are unchanged.
    /// </summary>
    public static WaveFormat ToStandardFormat(WaveFormat format)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat)
        {
            return WaveFormat.CreateIeeeFloatWaveFormat(format.SampleRate, format.Channels);
        }

        if (format.Encoding == WaveFormatEncoding.Pcm)
        {
            return new WaveFormat(format.SampleRate, format.BitsPerSample, format.Channels);
        }

        if (format.Encoding == WaveFormatEncoding.Extensible && format is WaveFormatExtensible extensible)
        {
            if (extensible.SubFormat == FloatSubType)
            {
                return WaveFormat.CreateIeeeFloatWaveFormat(format.SampleRate, format.Channels);
            }

            if (extensible.SubFormat == PcmSubType)
            {
                return new WaveFormat(format.SampleRate, format.BitsPerSample, format.Channels);
            }
        }

        throw new NotSupportedException($"不支持的音频采集格式：{format}");
    }
}
