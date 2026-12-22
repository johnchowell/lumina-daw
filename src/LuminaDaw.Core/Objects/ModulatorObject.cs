namespace LuminaDaw.Core.Objects;

public enum LfoShape { Sine, Triangle, Saw, Square, SampleHold }

/// <summary>Abstract base modulator capable of modulating any native or wrapped effect parameter.</summary>
public abstract class ModulatorObject : DomainObject
{
    public string TargetEffectId { get; set; } = string.Empty;
    public string TargetParameter { get; set; } = string.Empty;
    public double Depth { get; set; } = 0.25;
    public bool Bipolar { get; set; } = true;
    public double RateHz { get; set; } = 1.5;
    public bool IsEnabled { get; set; } = true;
    public double LastValue { get; protected set; }

    public double Evaluate(double timeSeconds, double inputLevel)
    {
        if (!IsEnabled) return 0.0;
        double raw = EvaluateCore(timeSeconds, inputLevel);
        LastValue = Bipolar ? (raw * 2.0 - 1.0) * Depth : raw * Depth;
        return LastValue;
    }

    protected abstract double EvaluateCore(double timeSeconds, double inputLevel);
}

public sealed class LfoModulatorObject : ModulatorObject
{
    public LfoShape Shape { get; set; } = LfoShape.Sine;
    private double _lastStepPhase = -1.0;
    private double _held = 0.5;
    private readonly Random _rng = new(42);

    public LfoModulatorObject()
    {
        Name = "LFO";
        ColorHex = "#22D3EE";
    }

    protected override double EvaluateCore(double timeSeconds, double inputLevel)
    {
        double phase = (timeSeconds * Math.Max(0.01, RateHz)) % 1.0;
        switch (Shape)
        {
            case LfoShape.Triangle: return 1.0 - 2.0 * Math.Abs(phase - 0.5);
            case LfoShape.Saw: return phase;
            case LfoShape.Square: return phase < 0.5 ? 1.0 : 0.0;
            case LfoShape.SampleHold:
                if (phase < _lastStepPhase || _lastStepPhase < 0) _held = _rng.NextDouble();
                _lastStepPhase = phase;
                return _held;
            default:
                return 0.5 + 0.5 * Math.Sin(phase * Math.PI * 2.0);
        }
    }
}

public sealed class EnvelopeFollowerObject : ModulatorObject
{
    private double _smoothed;
    public double SmoothFactor { get; set; } = 0.15;

    public EnvelopeFollowerObject()
    {
        Name = "Env Follower";
        ColorHex = "#F59E0B";
        Bipolar = false;
    }

    protected override double EvaluateCore(double timeSeconds, double inputLevel)
    {
        _smoothed += SmoothFactor * (Math.Clamp(inputLevel, 0.0, 1.0) - _smoothed);
        return _smoothed;
    }
}

public sealed class StepModulatorObject : ModulatorObject
{
    public double[] Steps { get; set; } = [0.1, 0.4, 0.9, 0.3, 0.7, 0.2, 1.0, 0.5];

    public StepModulatorObject()
    {
        Name = "Step Mod";
        ColorHex = "#C084FC";
        Bipolar = false;
        RateHz = 2.0;
    }

    protected override double EvaluateCore(double timeSeconds, double inputLevel)
    {
        if (Steps.Length == 0) return 0.0;
        int idx = (int)(timeSeconds * Math.Max(0.1, RateHz)) % Steps.Length;
        return Math.Clamp(Steps[idx], 0.0, 1.0);
    }
}

public sealed class AutomationPointObject
{
    public double Beat { get; set; }
    public double Value { get; set; }
    public double Tension { get; set; } // -1..+1 curve bend
}

/// <summary>Bezier-interpolated automation lane attached to any track or effect parameter.</summary>
public sealed class AutomationLaneObject : DomainObject
{
    public string TargetParameter { get; set; } = "VolumeDb";
    public bool IsEnabled { get; set; } = true;
    public List<AutomationPointObject> Points { get; set; } = new();

    public double? Evaluate(double beat)
    {
        if (!IsEnabled || Points.Count == 0) return null;
        if (beat <= Points[0].Beat) return Points[0].Value;
        if (beat >= Points[^1].Beat) return Points[^1].Value;

        for (int i = 0; i < Points.Count - 1; i++)
        {
            var a = Points[i];
            var b = Points[i + 1];
            if (beat >= a.Beat && beat <= b.Beat)
            {
                double t = (beat - a.Beat) / Math.Max(1e-6, b.Beat - a.Beat);
                if (Math.Abs(a.Tension) > 1e-4)
                    t = Math.Pow(t, Math.Pow(2.0, -a.Tension * 2.0));
                return a.Value + (b.Value - a.Value) * t;
            }
        }
        return Points[^1].Value;
    }
}
