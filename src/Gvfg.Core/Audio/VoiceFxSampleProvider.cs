using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Gvfg.Core.Audio;

/// <summary>
/// Real-time mono voice effect chain: pitch shift, high/low cut, tone shelves, ring modulation,
/// soft saturation, echo and output gain. It wraps a mono 48 kHz sample source.
/// The public <see cref="Configure"/> method is thread-safe and can be called from a UI thread.
/// </summary>
public sealed class VoiceFxSampleProvider : ISampleProvider
{
    public const int PitchFftSize = 1024;
    public const long PitchOversampling = 4;
    private const int MaxEchoMilliseconds = 1000;

    private readonly ISampleProvider _source;
    private readonly object _gate = new();
    private readonly int _sampleRate;
    private readonly BiquadFilter _lowCut = new();
    private readonly BiquadFilter _highCut = new();
    private readonly BiquadFilter _lowShelf = new();
    private readonly BiquadFilter _highShelf = new();
    private readonly float[] _echoBuffer;

    private bool _active;
    private bool _pending;
    private bool _requestedActive;
    private VoiceParameters _parameters = VoiceParameters.Dry;
    private VoiceParameters _requestedParameters = VoiceParameters.Dry;

    private SmbPitchShiftingSampleProvider? _pitchShifter;
    private bool _pitchActive;
    private bool _echoActive;
    private int _echoPosition;
    private int _echoDelaySamples = 1;
    private float _echoMix;
    private float _echoFeedback;
    private double _ringPhase;
    private double _ringIncrement;
    private float _ringMix;
    private float _driveGain;
    private float _driveNormalization;
    private bool _driveActive;
    private float _outputGain = 1f;

    public VoiceFxSampleProvider(ISampleProvider source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        if (source.WaveFormat.Channels != 1)
        {
            throw new ArgumentException("VoiceFxSampleProvider expects a mono source.", nameof(source));
        }

        _sampleRate = source.WaveFormat.SampleRate;
        WaveFormat = source.WaveFormat;
        _echoBuffer = new float[Math.Max(1, _sampleRate * MaxEchoMilliseconds / 1000)];
    }

    public WaveFormat WaveFormat { get; }

    /// <summary>True when effect processing is currently engaged (after the next read applies pending changes).</summary>
    public bool IsEngaged
    {
        get
        {
            lock (_gate)
            {
                return _pending ? _requestedActive : _active;
            }
        }
    }

    /// <summary>
    /// Thread-safe configuration entry point. Setting a transparent parameter set or
    /// <paramref name="enabled"/> to false puts the chain into a true sample-transparent bypass.
    /// </summary>
    public void Configure(VoiceParameters parameters, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        lock (_gate)
        {
            bool active = enabled && !parameters.IsTransparent;
            if (_pending && active == _requestedActive && parameters == _requestedParameters)
            {
                return;
            }

            if (!_pending && active == _active && parameters == _parameters)
            {
                return;
            }

            _requestedActive = active;
            _requestedParameters = parameters;
            _pending = true;
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        lock (_gate)
        {
            ApplyPendingConfiguration();

            if (!_active)
            {
                return _source.Read(buffer, offset, count);
            }

            int samplesRead = _pitchActive && _pitchShifter is not null
                ? _pitchShifter.Read(buffer, offset, count)
                : _source.Read(buffer, offset, count);

            for (int i = 0; i < samplesRead; i++)
            {
                buffer[offset + i] = ProcessSample(buffer[offset + i]);
            }

            return samplesRead;
        }
    }

    private void ApplyPendingConfiguration()
    {
        if (!_pending)
        {
            return;
        }

        _pending = false;
        _active = _requestedActive;
        _parameters = _requestedParameters;

        if (!_active)
        {
            _pitchShifter = null;
            _pitchActive = false;
            _echoActive = false;
            Array.Clear(_echoBuffer);
            _echoPosition = 0;
            return;
        }

        VoiceParameters p = _parameters;

        _lowCut.SetHighPass(_sampleRate, p.LowCutHz);
        _highCut.SetLowPass(_sampleRate, p.HighCutHz);
        _lowShelf.SetLowShelf(_sampleRate, 220d, p.LowShelfDb);
        _highShelf.SetHighShelf(_sampleRate, 3500d, p.HighShelfDb);

        float ratio = AudioMath.SemitonesToRatio(Math.Clamp(p.PitchSemitones, -12f, 12f));
        _pitchActive = MathF.Abs(ratio - 1f) > 0.002f;
        _pitchShifter = _pitchActive
            ? new SmbPitchShiftingSampleProvider(_source, PitchFftSize, PitchOversampling, ratio)
            : null;

        _ringMix = Math.Clamp(p.RingMix, 0f, 1f);
        float ringHz = Math.Clamp(p.RingHz, 0f, _sampleRate / 4f);
        if (_ringMix < 0.0001f || ringHz < 0.001f)
        {
            _ringMix = 0f;
        }

        _ringPhase = 0d;
        _ringIncrement = 2d * Math.PI * ringHz / _sampleRate;

        float drive = Math.Clamp(p.Drive, 0f, 1f);
        _driveActive = drive >= 0.0001f;
        _driveGain = 1f + drive * 10f;
        _driveNormalization = 1f / MathF.Tanh(_driveGain);

        _echoMix = Math.Clamp(p.EchoMix, 0f, 0.8f);
        _echoFeedback = Math.Clamp(p.EchoFeedback, 0f, 0.75f);
        _echoDelaySamples = Math.Clamp(
            (int)MathF.Round(Math.Clamp(p.EchoDelayMs, 1f, MaxEchoMilliseconds - 1f) * _sampleRate / 1000f),
            1,
            _echoBuffer.Length - 1);
        _echoActive = _echoMix > 0.0001f;
        _echoPosition = 0;
        Array.Clear(_echoBuffer);

        _outputGain = AudioMath.DbToLinear(Math.Clamp(p.OutputGainDb, -24f, 24f));
    }

    private float ProcessSample(float sample)
    {
        double value = sample;

        if (_lowCut.Enabled)
        {
            value = _lowCut.Process(value);
        }

        if (_highCut.Enabled)
        {
            value = _highCut.Process(value);
        }

        if (_lowShelf.Enabled)
        {
            value = _lowShelf.Process(value);
        }

        if (_highShelf.Enabled)
        {
            value = _highShelf.Process(value);
        }

        if (_ringMix > 0f)
        {
            double modulator = Math.Sin(_ringPhase);
            value *= (1d - _ringMix) + modulator * _ringMix;
            _ringPhase += _ringIncrement;
            if (_ringPhase >= 2d * Math.PI)
            {
                _ringPhase -= 2d * Math.PI;
            }
        }

        if (_driveActive)
        {
            value = Math.Tanh(value * _driveGain) * _driveNormalization;
        }

        if (_echoActive)
        {
            int readPosition = _echoPosition - _echoDelaySamples;
            if (readPosition < 0)
            {
                readPosition += _echoBuffer.Length;
            }

            float delayed = _echoBuffer[readPosition];
            _echoBuffer[_echoPosition] = (float)(value + delayed * _echoFeedback);
            _echoPosition++;
            if (_echoPosition >= _echoBuffer.Length)
            {
                _echoPosition = 0;
            }

            value += delayed * _echoMix;
        }

        value *= _outputGain;
        if (!double.IsFinite(value))
        {
            return 0f;
        }

        // Leave room for downstream mixing, but prevent a broken filter state from producing garbage.
        return (float)Math.Clamp(value, -4d, 4d);
    }
}
