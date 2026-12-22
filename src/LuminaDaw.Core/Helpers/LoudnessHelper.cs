using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Helpers;

public sealed record LoudnessReport(double MomentaryLufs, double ShortTermLufs, double IntegratedLufs, double TruePeakDbTp);

/// <summary>
/// ITU-R BS.1770-4 / EBU R128 loudness and 4x oversampled True Peak (dBTP) analyzer and normalizer.
/// </summary>
public static class LoudnessHelper
{
    public static LoudnessReport Measure(AudioBufferObject buffer)
    {
        if (buffer.FrameCount == 0 || buffer.Channels == 0)
            return new LoudnessReport(-70.0, -70.0, -70.0, -120.0);

        int sr = Math.Max(44100, buffer.SampleRate);
        int chCount = Math.Min(2, buffer.Channels);
        var weighted = new double[chCount][];
        for (int c = 0; c < chCount; c++)
            weighted[c] = ApplyKWeighting(buffer.Samples[c], sr);

        int blockSamples = Math.Max(1, (int)(sr * 0.400)); // 400ms BS.1770 gating block
        int stepSamples = Math.Max(1, blockSamples / 4);    // 75% overlap
        var blockEnergies = new List<double>();

        for (int start = 0; start < buffer.FrameCount; start += stepSamples)
        {
            int len = Math.Min(blockSamples, buffer.FrameCount - start);
            if (len < blockSamples / 4 && blockEnergies.Count > 0) break;
            double zSum = 0.0;
            for (int c = 0; c < chCount; c++)
            {
                double sq = 0.0;
                var w = weighted[c];
                for (int i = 0; i < len; i++) sq += w[start + i] * w[start + i];
                zSum += sq / len;
            }
            blockEnergies.Add(zSum);
        }

        double momentary = blockEnergies.Count > 0 ? EnergyToLufs(blockEnergies[^1]) : -70.0;
        double shortTerm = blockEnergies.Count > 0
            ? EnergyToLufs(blockEnergies.TakeLast(Math.Min(30, blockEnergies.Count)).Average())
            : -70.0;

        // Absolute gate at -70 LUFS
        var absGated = blockEnergies.Where(e => EnergyToLufs(e) > -70.0).ToList();
        double integrated = -70.0;
        if (absGated.Count > 0)
        {
            double absMeanLufs = EnergyToLufs(absGated.Average());
            double relThreshold = absMeanLufs - 10.0;
            var relGated = absGated.Where(e => EnergyToLufs(e) > relThreshold).ToList();
            if (relGated.Count > 0)
                integrated = EnergyToLufs(relGated.Average());
        }

        double truePeak = MeasureTruePeakDbTp(buffer);
        return new LoudnessReport(momentary, shortTerm, integrated, truePeak);
    }

    public static double MeasureTruePeakDbTp(AudioBufferObject buffer)
    {
        double maxPeak = 0.0;
        for (int c = 0; c < buffer.Channels; c++)
        {
            var s = buffer.Samples[c];
            for (int i = 0; i < s.Length; i++)
            {
                double a = Math.Abs(s[i]);
                if (a > maxPeak) maxPeak = a;

                // 4x Catmull-Rom cubic inter-sample peak estimation
                if (i >= 1 && i + 2 < s.Length)
                {
                    double y0 = s[i - 1], y1 = s[i], y2 = s[i + 1], y3 = s[i + 2];
                    for (int k = 1; k <= 3; k++)
                    {
                        double t = k * 0.25;
                        double t2 = t * t, t3 = t2 * t;
                        double interp = 0.5 * ((2 * y1) + (-y0 + y2) * t + (2 * y0 - 5 * y1 + 4 * y2 - y3) * t2 + (-y0 + 3 * y1 - 3 * y2 + y3) * t3);
                        double ia = Math.Abs(interp);
                        if (ia > maxPeak) maxPeak = ia;
                    }
                }
            }
        }
        return DspMathHelper.LinearToDb(maxPeak);
    }

    public static void NormalizeToLufsWithCeiling(AudioBufferObject buffer, double targetLufs, double truePeakCeilingDb)
    {
        var report = Measure(buffer);
        if (report.IntegratedLufs <= -69.5) return;

        double gainDb = targetLufs - report.IntegratedLufs;
        double gain = DspMathHelper.DbToLinear(gainDb);
        double ceilingLin = DspMathHelper.DbToLinear(truePeakCeilingDb);

        for (int c = 0; c < buffer.Channels; c++)
        {
            var s = buffer.Samples[c];
            for (int i = 0; i < s.Length; i++)
                s[i] *= gain;
        }

        // Apply transparent true-peak brickwall limiter if any sample exceeds ceiling
        if (buffer.Channels >= 2)
        {
            var limiter = new TruePeakLimiterEffect();
            limiter.SetParam("CeilingDb", truePeakCeilingDb);
            limiter.ProcessBlock(buffer.Samples[0], buffer.Samples[1], buffer.FrameCount, buffer.SampleRate);
        }
        else if (buffer.Channels == 1)
        {
            var s = buffer.Samples[0];
            for (int i = 0; i < s.Length; i++) s[i] = Math.Clamp(s[i], -ceilingLin, ceilingLin);
        }
        buffer.InvalidateMipmaps();
    }

    private static double EnergyToLufs(double energy) =>
        energy <= 1e-12 ? -70.0 : -0.691 + 10.0 * Math.Log10(energy);

    private static double[] ApplyKWeighting(double[] src, int sampleRate)
    {
        // Stage 1: +4 dB high-shelf head-acoustics filter (BS.1770)
        // Stage 2: RLB high-pass filter (~38 Hz)
        double[] stage1 = RunBiquad(src, 1.53512485958697, -2.69169618940638, 1.19839281085285, -1.69065929318241, 0.73248077421585);
        return RunBiquad(stage1, 1.0, -2.0, 1.0, -1.99004745483398, 0.99007225036621);
    }

    private static double[] RunBiquad(double[] x, double b0, double b1, double b2, double a1, double a2)
    {
        var y = new double[x.Length];
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double xi = x[i];
            double yi = b0 * xi + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = xi;
            y2 = y1; y1 = yi;
            y[i] = yi;
        }
        return y;
    }
}
