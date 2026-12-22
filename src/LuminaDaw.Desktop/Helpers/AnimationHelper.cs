using System.Diagnostics;

namespace LuminaDaw.Desktop.Helpers;

/// <summary>Shared high-resolution animation clock and pulse math for 60–120 FPS UI effects.</summary>
public static class AnimationHelper
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    public static double ElapsedSeconds => Clock.Elapsed.TotalSeconds;

    public static float BeatPulse(double currentBeat, bool isPlaying)
    {
        if (!isPlaying) return 0.15f;
        double frac = currentBeat - Math.Floor(currentBeat);
        return (float)Math.Exp(-frac * 5.0);
    }
}
