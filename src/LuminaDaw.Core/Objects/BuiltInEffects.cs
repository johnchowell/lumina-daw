using LuminaDaw.Core.Helpers;

namespace LuminaDaw.Core.Objects;

/// <summary>3-band parametric equalizer (Low Shelf, True Mid Band-Pass Bell, High Shelf).</summary>
public sealed class ParametricEqEffect : EffectNodeObject
{
    public override string Category => "EQ";
    public override IReadOnlyList<EffectParameterSpec> ParameterSpecs { get; } =
    [
        new("LowGainDb", "Low Shelf", -12.0, 12.0, 0.0, "dB"),
        new("MidGainDb", "Mid Bell", -12.0, 12.0, 0.0, "dB"),
        new("HighGainDb", "High Shelf", -12.0, 12.0, 0.0, "dB"),
        new("LowFreqHz", "Low Freq", 40.0, 400.0, 110.0, "Hz"),
        new("HighFreqHz", "High Freq", 2000.0, 14000.0, 6500.0, "Hz")
    ];

    private double _lLowZ1, _lLowZ2, _rLowZ1, _rLowZ2;
    private double _lHighZ1, _rHighZ1;

    public ParametricEqEffect()
    {
        Name = "Lumina EQ";
        ColorHex = "#00B4FF";
        foreach (var s in ParameterSpecs) Parameters[s.Key] = s.Default;
        SaveSlot(true);
    }

    public override void ResetState()
    {
        base.ResetState();
        _lLowZ1 = _lLowZ2 = _rLowZ1 = _rLowZ2 = _lHighZ1 = _rHighZ1 = 0.0;
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        double lowGain = DspMathHelper.DbToLinear(GetParam("LowGainDb")) - 1.0;
        double midGain = DspMathHelper.DbToLinear(GetParam("MidGainDb")) - 1.0;
        double highGain = DspMathHelper.DbToLinear(GetParam("HighGainDb")) - 1.0;

        double lowAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * Math.Clamp(GetParam("LowFreqHz", 110), 20, 600) / sampleRate);
        double highAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * Math.Clamp(GetParam("HighFreqHz", 6500), 1500, 18000) / sampleRate);

        for (int i = 0; i < frames; i++)
        {
            double xL = left[i], xR = right[i];
            _lLowZ1 += lowAlpha * (xL - _lLowZ1);
            _lLowZ2 += lowAlpha * (_lLowZ1 - _lLowZ2);
            _rLowZ1 += lowAlpha * (xR - _rLowZ1);
            _rLowZ2 += lowAlpha * (_rLowZ1 - _rLowZ2);

            _lHighZ1 += highAlpha * (xL - _lHighZ1);
            _rHighZ1 += highAlpha * (xR - _rHighZ1);
            double hiL = xL - _lHighZ1;
            double hiR = xR - _rHighZ1;

            // True mid band isolated between low and high crossovers
            double midL = _lHighZ1 - _lLowZ2;
            double midR = _rHighZ1 - _rLowZ2;

            left[i] = xL + _lLowZ2 * lowGain + midL * midGain + hiL * highGain;
            right[i] = xR + _rLowZ2 * lowGain + midR * midGain + hiR * highGain;
        }
    }
}

/// <summary>Feed-forward stereo VCA dynamics compressor with makeup gain.</summary>
public sealed class DynamicsCompressorEffect : EffectNodeObject
{
    public override string Category => "Dynamics";
    public override IReadOnlyList<EffectParameterSpec> ParameterSpecs { get; } =
    [
        new("ThresholdDb", "Threshold", -40.0, 0.0, -14.0, "dB"),
        new("Ratio", "Ratio", 1.0, 20.0, 4.0, ":1"),
        new("AttackMs", "Attack", 0.5, 100.0, 10.0, "ms"),
        new("ReleaseMs", "Release", 15.0, 800.0, 120.0, "ms"),
        new("MakeupDb", "Makeup Gain", -6.0, 18.0, 2.0, "dB")
    ];

    private double _envDb = -96.0;
    public double LastGainReductionDb { get; private set; }

    public DynamicsCompressorEffect()
    {
        Name = "Prism Comp";
        ColorHex = "#FFD60A";
        foreach (var s in ParameterSpecs) Parameters[s.Key] = s.Default;
        SaveSlot(true);
    }

    public override void ResetState()
    {
        base.ResetState();
        _envDb = -96.0;
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        double thresh = GetParam("ThresholdDb", -14.0);
        double ratio = Math.Max(1.0, GetParam("Ratio", 4.0));
        double atk = Math.Exp(-1.0 / (Math.Max(0.5, GetParam("AttackMs", 10.0)) * 0.001 * sampleRate));
        double rel = Math.Exp(-1.0 / (Math.Max(5.0, GetParam("ReleaseMs", 120.0)) * 0.001 * sampleRate));
        double makeup = DspMathHelper.DbToLinear(GetParam("MakeupDb", 2.0));
        double maxGr = 0.0;

        for (int i = 0; i < frames; i++)
        {
            double peak = Math.Max(Math.Abs(left[i]), Math.Abs(right[i]));
            double inDb = DspMathHelper.LinearToDb(peak);
            _envDb = inDb > _envDb ? atk * _envDb + (1.0 - atk) * inDb : rel * _envDb + (1.0 - rel) * inDb;

            double grDb = 0.0;
            if (_envDb > thresh)
                grDb = (thresh - _envDb) * (1.0 - 1.0 / ratio);

            if (grDb < maxGr) maxGr = grDb;
            double gain = DspMathHelper.DbToLinear(grDb) * makeup;
            left[i] *= gain;
            right[i] *= gain;
        }
        LastGainReductionDb = maxGr;
    }
}

/// <summary>Warm analog-style asymmetric tape saturation with tone control.</summary>
public sealed class TapeSaturationEffect : EffectNodeObject
{
    public override string Category => "Saturation";
    public override IReadOnlyList<EffectParameterSpec> ParameterSpecs { get; } =
    [
        new("DriveDb", "Tape Drive", 0.0, 24.0, 6.0, "dB"),
        new("ToneHz", "Tone Cutoff", 2000.0, 18000.0, 12000.0, "Hz"),
        new("Bias", "Tape Bias", 0.0, 0.35, 0.08, "")
    ];

    private double _lpL, _lpR;

    public TapeSaturationEffect()
    {
        Name = "Solaris Tape";
        ColorHex = "#FF2E97";
        foreach (var s in ParameterSpecs) Parameters[s.Key] = s.Default;
        OversamplingFactor = 2;
        SaveSlot(true);
    }

    public override void ResetState()
    {
        base.ResetState();
        _lpL = _lpR = 0.0;
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        double drive = DspMathHelper.DbToLinear(GetParam("DriveDb", 6.0));
        double bias = GetParam("Bias", 0.08);
        double alpha = 1.0 - Math.Exp(-2.0 * Math.PI * Math.Clamp(GetParam("ToneHz", 12000), 1000, 20000) / sampleRate);
        double norm = 1.0 / Math.Tanh(drive + 0.01);

        for (int i = 0; i < frames; i++)
        {
            double sL = (Math.Tanh(left[i] * drive + bias) - Math.Tanh(bias)) * norm;
            double sR = (Math.Tanh(right[i] * drive + bias) - Math.Tanh(bias)) * norm;
            _lpL += alpha * (sL - _lpL);
            _lpR += alpha * (sR - _lpR);
            left[i] = _lpL;
            right[i] = _lpR;
        }
    }
}

/// <summary>Sample-rate-scaled Schroeder/Freeverb stereo reverb with allpass diffusion.</summary>
public sealed class AlgorithmicReverbEffect : EffectNodeObject
{
    public override string Category => "Spatial";
    public override IReadOnlyList<EffectParameterSpec> ParameterSpecs { get; } =
    [
        new("Decay", "Room Decay", 0.15, 0.95, 0.82, ""),
        new("Damping", "HF Damping", 0.05, 0.85, 0.35, "")
    ];

    private static readonly int[] BaseCombL = [1116, 1188, 1277, 1356];
    private static readonly int[] BaseCombR = [1139, 1211, 1300, 1379];
    private static readonly int[] BaseAllpass = [556, 441];

    private int _configuredSr;
    private double[][] _combsL = Array.Empty<double[]>();
    private double[][] _combsR = Array.Empty<double[]>();
    private double[][] _apL = Array.Empty<double[]>();
    private double[][] _apR = Array.Empty<double[]>();
    private readonly int[] _idxL = new int[4];
    private readonly int[] _idxR = new int[4];
    private readonly int[] _apIdxL = new int[2];
    private readonly int[] _apIdxR = new int[2];
    private readonly double[] _dampL = new double[4];
    private readonly double[] _dampR = new double[4];

    public AlgorithmicReverbEffect()
    {
        Name = "Nebula Verb";
        ColorHex = "#00B4FF";
        DryWet = 0.32;
        foreach (var s in ParameterSpecs) Parameters[s.Key] = s.Default;
        EnsureBuffers(48000);
        SaveSlot(true);
    }

    private void EnsureBuffers(int sampleRate)
    {
        if (_configuredSr == sampleRate && _combsL.Length == 4) return;
        _configuredSr = sampleRate;
        double scale = sampleRate / 44100.0;
        _combsL = BaseCombL.Select(n => new double[Math.Max(64, (int)Math.Round(n * scale))]).ToArray();
        _combsR = BaseCombR.Select(n => new double[Math.Max(64, (int)Math.Round(n * scale))]).ToArray();
        _apL = BaseAllpass.Select(n => new double[Math.Max(32, (int)Math.Round(n * scale))]).ToArray();
        _apR = BaseAllpass.Select(n => new double[Math.Max(32, (int)Math.Round(n * scale))]).ToArray();
        Array.Clear(_idxL); Array.Clear(_idxR);
        Array.Clear(_apIdxL); Array.Clear(_apIdxR);
        Array.Clear(_dampL); Array.Clear(_dampR);
    }

    public override void ResetState()
    {
        base.ResetState();
        foreach (var b in _combsL) Array.Clear(b);
        foreach (var b in _combsR) Array.Clear(b);
        foreach (var b in _apL) Array.Clear(b);
        foreach (var b in _apR) Array.Clear(b);
        Array.Clear(_dampL);
        Array.Clear(_dampR);
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        EnsureBuffers(sampleRate);
        double fb = Math.Clamp(GetParam("Decay", 0.82), 0.1, 0.95);
        double damp = Math.Clamp(GetParam("Damping", 0.35), 0.05, 0.9);

        for (int i = 0; i < frames; i++)
        {
            double monoIn = 0.25 * (left[i] + right[i]);
            double accL = 0.0, accR = 0.0;
            for (int k = 0; k < 4; k++)
            {
                var bufL = _combsL[k];
                int pL = _idxL[k];
                double oL = bufL[pL];
                _dampL[k] = oL * (1.0 - damp) + _dampL[k] * damp;
                bufL[pL] = monoIn + _dampL[k] * fb;
                _idxL[k] = (pL + 1) % bufL.Length;
                accL += oL;

                var bufR = _combsR[k];
                int pR = _idxR[k];
                double oR = bufR[pR];
                _dampR[k] = oR * (1.0 - damp) + _dampR[k] * damp;
                bufR[pR] = monoIn + _dampR[k] * fb;
                _idxR[k] = (pR + 1) % bufR.Length;
                accR += oR;
            }

            // 2-stage allpass diffusion for lush smooth tails
            for (int a = 0; a < 2; a++)
            {
                var apBufL = _apL[a];
                int pL = _apIdxL[a];
                double bufOutL = apBufL[pL];
                apBufL[pL] = accL + bufOutL * 0.5;
                accL = bufOutL - accL * 0.5;
                _apIdxL[a] = (pL + 1) % apBufL.Length;

                var apBufR = _apR[a];
                int pR = _apIdxR[a];
                double bufOutR = apBufR[pR];
                apBufR[pR] = accR + bufOutR * 0.5;
                accR = bufOutR - accR * 0.5;
                _apIdxR[a] = (pR + 1) % apBufR.Length;
            }

            left[i] = accL * 0.42;
            right[i] = accR * 0.42;
        }
    }
}

/// <summary>Ping-pong stereo delay with smoothed read tap and damped feedback.</summary>
public sealed class StereoDelayEffect : EffectNodeObject
{
    public override string Category => "Delay";
    public override IReadOnlyList<EffectParameterSpec> ParameterSpecs { get; } =
    [
        new("TimeMsL", "Left Delay", 10.0, 1500.0, 375.0, "ms"),
        new("TimeMsR", "Right Delay", 10.0, 1500.0, 500.0, "ms"),
        new("Feedback", "Feedback", 0.0, 0.90, 0.45, ""),
        new("PingPong", "Ping Pong", 0.0, 1.0, 1.0, "")
    ];

    private double[] _bufL = new double[384000];
    private double[] _bufR = new double[384000];
    private int _writePos;
    private double _fbFilterL, _fbFilterR;
    private double _smoothDelayL, _smoothDelayR;

    public StereoDelayEffect()
    {
        Name = "Echo Pulse";
        ColorHex = "#00B4FF";
        DryWet = 0.28;
        foreach (var s in ParameterSpecs) Parameters[s.Key] = s.Default;
        SaveSlot(true);
    }

    public override void ResetState()
    {
        base.ResetState();
        Array.Clear(_bufL);
        Array.Clear(_bufR);
        _fbFilterL = _fbFilterR = 0.0;
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        int len = _bufL.Length;
        double targetDL = Math.Clamp(GetParam("TimeMsL", 375) * 0.001 * sampleRate, 1, len - 4);
        double targetDR = Math.Clamp(GetParam("TimeMsR", 500) * 0.001 * sampleRate, 1, len - 4);
        if (_smoothDelayL <= 0) { _smoothDelayL = targetDL; _smoothDelayR = targetDR; }

        double fb = Math.Clamp(GetParam("Feedback", 0.45), 0.0, 0.90);
        bool pingPong = GetParam("PingPong", 1.0) >= 0.5;

        for (int i = 0; i < frames; i++)
        {
            _smoothDelayL += 0.002 * (targetDL - _smoothDelayL);
            _smoothDelayR += 0.002 * (targetDR - _smoothDelayR);

            double outL = ReadFrac(_bufL, _writePos - _smoothDelayL, len);
            double outR = ReadFrac(_bufR, _writePos - _smoothDelayR, len);

            _fbFilterL = 0.75 * outL + 0.25 * _fbFilterL;
            _fbFilterR = 0.75 * outR + 0.25 * _fbFilterR;

            if (pingPong)
            {
                _bufL[_writePos] = left[i] + _fbFilterR * fb;
                _bufR[_writePos] = right[i] + _fbFilterL * fb;
            }
            else
            {
                _bufL[_writePos] = left[i] + _fbFilterL * fb;
                _bufR[_writePos] = right[i] + _fbFilterR * fb;
            }
            _writePos = (_writePos + 1) % len;
            left[i] = outL;
            right[i] = outR;
        }
    }

    private static double ReadFrac(double[] buf, double pos, int len)
    {
        while (pos < 0) pos += len;
        int i0 = (int)pos % len;
        int i1 = (i0 + 1) % len;
        double f = pos - Math.Floor(pos);
        return buf[i0] + (buf[i1] - buf[i0]) * f;
    }
}

/// <summary>True 2 ms lookahead brickwall mastering limiter.</summary>
public sealed class TruePeakLimiterEffect : EffectNodeObject
{
    public override string Category => "Mastering";
    public override IReadOnlyList<EffectParameterSpec> ParameterSpecs { get; } =
    [
        new("CeilingDb", "Ceiling", -6.0, -0.1, -1.0, "dB"),
        new("ReleaseMs", "Release", 10.0, 300.0, 60.0, "ms")
    ];

    private double[] _lookL = new double[256];
    private double[] _lookR = new double[256];
    private int _lookPos;
    private double _gain = 1.0;

    public TruePeakLimiterEffect()
    {
        Name = "Apex Limiter";
        ColorHex = "#FF2E97";
        foreach (var s in ParameterSpecs) Parameters[s.Key] = s.Default;
        OversamplingFactor = 2;
        LatencySamples = 96;
        SaveSlot(true);
    }

    public override void ResetState()
    {
        base.ResetState();
        Array.Clear(_lookL);
        Array.Clear(_lookR);
        _gain = 1.0;
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        int lookSamples = Math.Clamp((int)(sampleRate * 0.002), 16, 1024);
        if (_lookL.Length < lookSamples)
        {
            _lookL = new double[lookSamples];
            _lookR = new double[lookSamples];
            _lookPos = 0;
        }
        LatencySamples = lookSamples;

        double ceiling = DspMathHelper.DbToLinear(Math.Clamp(GetParam("CeilingDb", -1.0), -12.0, -0.05));
        double attackCoef = Math.Exp(-1.0 / (lookSamples * 0.5));
        double releaseCoef = Math.Exp(-1.0 / (Math.Max(5.0, GetParam("ReleaseMs", 60.0)) * 0.001 * sampleRate));

        for (int i = 0; i < frames; i++)
        {
            double inL = left[i], inR = right[i];
            double delL = _lookL[_lookPos];
            double delR = _lookR[_lookPos];
            _lookL[_lookPos] = inL;
            _lookR[_lookPos] = inR;
            _lookPos = (_lookPos + 1) % lookSamples;

            double lookPeak = Math.Max(Math.Max(Math.Abs(inL), Math.Abs(inR)), Math.Max(Math.Abs(delL), Math.Abs(delR)));
            double targetGain = lookPeak > ceiling ? ceiling / lookPeak : 1.0;
            _gain = targetGain < _gain
                ? Math.Min(targetGain, _gain * attackCoef + targetGain * (1.0 - attackCoef))
                : _gain * releaseCoef + targetGain * (1.0 - releaseCoef);

            left[i] = Math.Clamp(delL * _gain, -ceiling, ceiling);
            right[i] = Math.Clamp(delR * _gain, -ceiling, ceiling);
        }
    }
}

/// <summary>Gain and Mid/Side stereo width utility.</summary>
public sealed class UtilityEffect : EffectNodeObject
{
    public override string Category => "Utility";
    public override IReadOnlyList<EffectParameterSpec> ParameterSpecs { get; } =
    [
        new("GainDb", "Output Gain", -24.0, 24.0, 0.0, "dB"),
        new("Width", "Stereo Width", 0.0, 2.0, 1.0, "")
    ];

    public UtilityEffect()
    {
        Name = "Core Utility";
        ColorHex = "#8EA2C2";
        foreach (var s in ParameterSpecs) Parameters[s.Key] = s.Default;
        SaveSlot(true);
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        double gain = DspMathHelper.DbToLinear(GetParam("GainDb", 0.0));
        double width = Math.Clamp(GetParam("Width", 1.0), 0.0, 2.0);
        for (int i = 0; i < frames; i++)
        {
            double mid = 0.5 * (left[i] + right[i]);
            double side = 0.5 * (left[i] - right[i]) * width;
            left[i] = (mid + side) * gain;
            right[i] = (mid - side) * gain;
        }
    }
}
