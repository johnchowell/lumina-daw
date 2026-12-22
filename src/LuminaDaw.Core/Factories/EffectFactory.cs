using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Factories;

/// <summary>Factory creating built-in DSP EffectNodeObject and ModulatorObject instances.</summary>
public static class EffectFactory
{
    public static readonly string[] AvailableEffects =
    [
        "Lumina EQ",
        "Prism Comp",
        "Solaris Tape",
        "Nebula Verb",
        "Echo Pulse",
        "Apex Limiter",
        "Core Utility"
    ];

    public static EffectNodeObject CreateEffect(string name) => name switch
    {
        "Lumina EQ" => new ParametricEqEffect(),
        "Prism Comp" => new DynamicsCompressorEffect(),
        "Solaris Tape" => new TapeSaturationEffect(),
        "Nebula Verb" => new AlgorithmicReverbEffect(),
        "Echo Pulse" => new StereoDelayEffect(),
        "Apex Limiter" => new TruePeakLimiterEffect(),
        _ => new UtilityEffect()
    };

    public static ModulatorObject CreateModulator(string kind) => kind switch
    {
        "Env Follower" => new EnvelopeFollowerObject(),
        "Step Mod" => new StepModulatorObject(),
        _ => new LfoModulatorObject()
    };
}
