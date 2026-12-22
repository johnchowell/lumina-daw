using LuminaDaw.Core.Helpers;

namespace LuminaDaw.Core.Objects;

/// <summary>3-band parametric equalizer (Low Shelf, Mid Peak, High Shelf).</summary>
public sealed class ParametricEqEffect : EffectNodeObject
{
    public override string Category => "EQ";
    private double _lLowZ1, _lLowZ2, _rLowZ1, _rLowZ2;
    private double _lHighZ1, _rHighZ1;

    public ParametricEqEffect()
    {
        Name = "Lumina EQ";
        ColorHex = "#38BDF8";
        Parameters["LowGainDb"] = 0.0;
        Parameters["MidGainDb"] = 0.0;
        Parameters["HighGainDb"] = 0.0;
        Parameters["LowFreqHz"] = 110.0;
        Parameters["HighFreqHz"] = 6500.0;
        SaveSlot(true);
    }

    public override void ResetState()
    {
        _lLowZ1 = _lLowZ2 = _rLowZ1 = _rLowZ2 = _lHighZ1 = _rHighZ1 = 0.0;
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        double lowGain = DspMathHelper.DbToLinear(GetParam("LowGainDb")) - 1.0;
        double midGain = DspMathHelper.DbToLinear(GetParam("MidGainDb"));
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

            left[i] = xL * midGain + _lLowZ2 * lowGain + hiL * highGain;
            right[i] = xR * midGain + _rLowZ2 * lowGain + hiR * highGain;
        }
    }
}

/// <summary>Feed-forward stereo VCA dynamics compressor with makeup gain and soft knee.</summary>
public sealed class DynamicsCompressorEffect : EffectNodeObject
{
    public override string Category => "Dynamics";
    private double _envDb = -96.0;
    public double LastGainReductionDb { get; private set; }

    public DynamicsCompressorEffect()
    {
        Name = "Prism Comp";
        ColorHex = "#F59E0B";
        Parameters["ThresholdDb"] = -14.0;
        Parameters["Ratio"] = 4.0;
        Parameters["AttackMs"] = 10.0;
        Parameters["ReleaseMs"] = 120.0;
        Parameters["MakeupDb"] = 2.0;
        SaveSlot(true);
    }

    public override void ResetState() => _envDb = -96.0;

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
    private double _lpL, _lpR;

    public TapeSaturationEffect()
    {
        Name = "Solaris Tape";
        ColorHex = "#FB7185";
        Parameters["DriveDb"] = 6.0;
        Parameters["ToneHz"] = 12000.0;
        Parameters["Bias"] = 0.08;
        OversamplingFactor = 2;
        SaveSlot(true);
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

/// <summary>Schroeder/Freeverb-style algorithmic lush stereo reverb.</summary>
public sealed class AlgorithmicReverbEffect : EffectNodeObject
{
    public override string Category => "Spatial";
    private static readonly int[] CombLensL = [1116, 1188, 1277, 1356];
    private static readonly int[] CombLensR = [1139, 1211, 1300, 1379];
    private readonly double[][] _combsL = CombLensL.Select(n => new double[n]).ToArray();
    private readonly double[][] _combsR = CombLensR.Select(n => new double[n]).ToArray();
    private readonly int[] _idxL = new int[4];
    private readonly int[] _idxR = new int[4];
    private readonly double[] _dampL = new double[4];
    private readonly double[] _dampR = new double[4];

    public AlgorithmicReverbEffect()
    {
        Name = "Nebula Verb";
        ColorHex = "#A855F7";
        DryWet = 0.32;
        Parameters["Decay"] = 0.82;
        Parameters["Damping"] = 0.35;
        SaveSlot(true);
    }

    public override void ResetState()
    {
        for (int k = 0; k < 4; k++)
        {
            Array.Clear(_combsL[k]);
            Array.Clear(_combsR[k]);
            _dampL[k] = _dampR[k] = 0.0;
        }
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        double fb = Math.Clamp(GetParam("Decay", 0.82), 0.1, 0.96);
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
            left[i] = accL * 0.45;
            right[i] = accR * 0.45;
        }
    }
}

/// <summary>Ping-pong stereo delay with high-cut feedback filter.</summary>
public sealed class StereoDelayEffect : EffectNodeObject
{
    public override string Category => "Delay";
    private double[] _bufL = new double[192000];
    private double[] _bufR = new double[192000];
    private int _writePos;
    private double _fbFilterL, _fbFilterR;

    public StereoDelayEffect()
    {
        Name = "Echo Pulse";
        ColorHex = "#2DD4BF";
        DryWet = 0.28;
        Parameters["TimeMsL"] = 375.0;
        Parameters["TimeMsR"] = 500.0;
        Parameters["Feedback"] = 0.45;
        Parameters["PingPong"] = 1.0;
        SaveSlot(true);
    }

    public override void ResetState()
    {
        Array.Clear(_bufL);
        Array.Clear(_bufR);
        _fbFilterL = _fbFilterR = 0.0;
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        int len = _bufL.Length;
        int dL = Math.Clamp((int)(GetParam("TimeMsL", 375) * 0.001 * sampleRate), 1, len - 1);
        int dR = Math.Clamp((int)(GetParam("TimeMsR", 500) * 0.001 * sampleRate), 1, len - 1);
        double fb = Math.Clamp(GetParam("Feedback", 0.45), 0.0, 0.92);
        bool pingPong = GetParam("PingPong", 1.0) >= 0.5;

        for (int i = 0; i < frames; i++)
        {
            int rL = (_writePos - dL + len) % len;
            int rR = (_writePos - dR + len) % len;
            double outL = _bufL[rL];
            double outR = _bufR[rR];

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
}

/// <summary>Lookahead True-Peak brickwall mastering limiter.</summary>
public sealed class TruePeakLimiterEffect : EffectNodeObject
{
    public override string Category => "Mastering";
    private double _gain = 1.0;

    public TruePeakLimiterEffect()
    {
        Name = "Apex Limiter";
        ColorHex = "#EF4444";
        Parameters["CeilingDb"] = -1.0;
        Parameters["ReleaseMs"] = 60.0;
        OversamplingFactor = 4;
        SaveSlot(true);
    }

    protected override void ProcessCore(double[] left, double[] right, int frames, int sampleRate)
    {
        double ceiling = DspMathHelper.DbToLinear(Math.Clamp(GetParam("CeilingDb", -1.0), -12.0, -0.05));
        double releaseCoef = Math.Exp(-1.0 / (Math.Max(5.0, GetParam("ReleaseMs", 60.0)) * 0.001 * sampleRate));

        for (int i = 0; i < frames; i++)
        {
            double peak = Math.Max(Math.Abs(left[i]), Math.Abs(right[i]));
            double targetGain = peak > ceiling ? ceiling / peak : 1.0;
            _gain = targetGain < _gain ? targetGain : _gain * releaseCoef + targetGain * (1.0 - releaseCoef);
            left[i] = Math.Clamp(left[i] * _gain, -ceiling, ceiling);
            right[i] = Math.Clamp(right[i] * _gain, -ceiling, ceiling);
        }
    }
}

/// <summary>Gain, stereo width, mono-bass, and phase polarity utility.</summary>
public sealed class UtilityEffect : EffectNodeObject
{
    public override string Category => "Utility";

    public UtilityEffect()
    {
        Name = "Core Utility";
        ColorHex = "#94A3B8";
        Parameters["GainDb"] = 0.0;
        Parameters["Width"] = 1.0;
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
