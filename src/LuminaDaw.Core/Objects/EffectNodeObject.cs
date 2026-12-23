using LuminaDaw.Core.Helpers;

namespace LuminaDaw.Core.Objects;

public enum EffectChannelMode
{
    Stereo,
    DualMono,
    MidOnly,
    SideOnly
}

public sealed record EffectParameterSpec(string Key, string DisplayName, double Min, double Max, double Default, string Unit = "");

/// <summary>
/// Abstract DSP processor implementing the Universal Plugin Wrapper:
/// phase-aligned Dry/Wet, Delta/Null Solo, Loudness Auto-Gain, Oversampling, Mid/Side split,
/// non-destructive modulation offsets, typed parameter metadata, and A/B morphing.
/// </summary>
public abstract class EffectNodeObject : DomainObject
{
    public abstract string Category { get; }
    public virtual IReadOnlyList<EffectParameterSpec> ParameterSpecs => Array.Empty<EffectParameterSpec>();

    public bool IsBypassed { get; set; }
    public double DryWet { get; set; } = 1.0;
    public bool DeltaSolo { get; set; }
    public bool AutoGainMatch { get; set; }
    public int OversamplingFactor { get; set; } = 1; // 1, 2, 4, 8
    public EffectChannelMode ChannelMode { get; set; } = EffectChannelMode.Stereo;
    public int LatencySamples { get; protected set; }

    public Dictionary<string, double> Parameters { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, double> SlotA { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, double> SlotB { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, double> _modOffsets = new(StringComparer.OrdinalIgnoreCase);
    private double[] _dryL = Array.Empty<double>();
    private double[] _dryR = Array.Empty<double>();
    private double[] _upL = Array.Empty<double>();
    private double[] _upR = Array.Empty<double>();
    private double _autoGainSmoothed = 1.0;

    /// <summary>Gets the effective modulated parameter value, clamped to its declared spec range without mutating base state.</summary>
    public double GetParam(string key, double fallback = 0.0)
    {
        double val = Parameters.TryGetValue(key, out double v) ? v : fallback;
        if (_modOffsets.TryGetValue(key, out double offset)) val += offset;
        var spec = ParameterSpecs.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return spec is not null ? Math.Clamp(val, spec.Min, spec.Max) : val;
    }

    public double GetBaseParam(string key, double fallback = 0.0) =>
        Parameters.TryGetValue(key, out double v) ? v : fallback;

    public void SetParam(string key, double value)
    {
        var spec = ParameterSpecs.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        Parameters[key] = spec is not null ? Math.Clamp(value, spec.Min, spec.Max) : value;
        Touch();
    }

    public void ClearModulationOffsets() => _modOffsets.Clear();

    public void AddModulationOffset(string key, double delta)
    {
        _modOffsets[key] = _modOffsets.TryGetValue(key, out double existing) ? existing + delta : delta;
    }

    public void SaveSlot(bool slotA)
    {
        var target = slotA ? SlotA : SlotB;
        target.Clear();
        foreach (var kv in Parameters) target[kv.Key] = kv.Value;
    }

    public void MorphAB(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        if (SlotA.Count == 0 || SlotB.Count == 0) return;
        foreach (var key in SlotA.Keys)
        {
            if (SlotB.TryGetValue(key, out double b))
                Parameters[key] = SlotA[key] + (b - SlotA[key]) * t;
        }
    }

    public virtual void ResetState()
    {
        _modOffsets.Clear();
        _autoGainSmoothed = 1.0;
    }

    public void ProcessBlock(double[] left, double[] right, int frames, int sampleRate)
    {
        if (IsBypassed || frames <= 0) return;

        if (_dryL.Length < frames)
        {
            _dryL = new double[frames];
            _dryR = new double[frames];
        }
        Array.Copy(left, _dryL, frames);
        Array.Copy(right, _dryR, frames);

        double inEnergy = 0.0;
        if (AutoGainMatch)
        {
            for (int i = 0; i < frames; i++)
                inEnergy += _dryL[i] * _dryL[i] + _dryR[i] * _dryR[i];
        }

        if (ChannelMode is EffectChannelMode.MidOnly or EffectChannelMode.SideOnly)
        {
            for (int i = 0; i < frames; i++)
            {
                double m = 0.5 * (left[i] + right[i]);
                double s = 0.5 * (left[i] - right[i]);
                left[i] = m;
                right[i] = s;
            }
        }

        int os = OversamplingFactor is 2 or 4 or 8 ? OversamplingFactor : 1;
        if (os == 1)
        {
            ProcessCore(left, right, frames, sampleRate);
        }
        else
        {
            ProcessOversampled(left, right, frames, sampleRate, os);
        }

        if (ChannelMode == EffectChannelMode.MidOnly)
        {
            for (int i = 0; i < frames; i++)
            {
                double origS = 0.5 * (_dryL[i] - _dryR[i]);
                double procM = left[i];
                left[i] = procM + origS;
                right[i] = procM - origS;
            }
        }
        else if (ChannelMode == EffectChannelMode.SideOnly)
        {
            for (int i = 0; i < frames; i++)
            {
                double origM = 0.5 * (_dryL[i] + _dryR[i]);
                double procS = right[i];
                left[i] = origM + procS;
                right[i] = origM - procS;
            }
        }

        if (AutoGainMatch && inEnergy > 1e-12)
        {
            double outEnergy = 0.0;
            for (int i = 0; i < frames; i++)
                outEnergy += left[i] * left[i] + right[i] * right[i];
            if (outEnergy > 1e-12)
            {
                double target = Math.Clamp(Math.Sqrt(inEnergy / outEnergy), 0.25, 4.0);
                for (int i = 0; i < frames; i++)
                {
                    _autoGainSmoothed += 0.005 * (target - _autoGainSmoothed);
                    left[i] *= _autoGainSmoothed;
                    right[i] *= _autoGainSmoothed;
                }
            }
        }

        double wet = Math.Clamp(DryWet, 0.0, 1.0);
        double dry = 1.0 - wet;

        if (DeltaSolo)
        {
            for (int i = 0; i < frames; i++)
            {
                left[i] = (left[i] - _dryL[i]) * wet;
                right[i] = (right[i] - _dryR[i]) * wet;
            }
        }
        else if (wet < 0.9999)
        {
            for (int i = 0; i < frames; i++)
            {
                left[i] = _dryL[i] * dry + left[i] * wet;
                right[i] = _dryR[i] * dry + right[i] * wet;
            }
        }
    }

    private void ProcessOversampled(double[] left, double[] right, int frames, int sampleRate, int factor)
    {
        int upFrames = frames * factor;
        if (_upL.Length < upFrames)
        {
            _upL = new double[upFrames];
            _upR = new double[upFrames];
        }
        DspMathHelper.UpsampleLinear(left, _upL, frames, factor);
        DspMathHelper.UpsampleLinear(right, _upR, frames, factor);
        ProcessCore(_upL, _upR, upFrames, sampleRate * factor);
        DspMathHelper.DownsampleBox(_upL, left, frames, factor);
        DspMathHelper.DownsampleBox(_upR, right, frames, factor);
    }

    protected abstract void ProcessCore(double[] left, double[] right, int frames, int sampleRate);
}
