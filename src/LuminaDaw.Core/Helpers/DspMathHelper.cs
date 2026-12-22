using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Helpers;

/// <summary>
/// Slim, reusable DSP math helper: decibels, pan laws, windowed-sinc resampling, TPDF dither, and noise shaping.
/// </summary>
public static class DspMathHelper
{
    public static double DbToLinear(double db) => db <= -120.0 ? 0.0 : Math.Pow(10.0, db / 20.0);

    public static double LinearToDb(double linear) =>
        linear <= 1e-12 ? -120.0 : 20.0 * Math.Log10(linear);

    public static double MidiToHz(double midiNote) =>
        440.0 * Math.Pow(2.0, (midiNote - 69.0) / 12.0);

    public static (double Left, double Right) ConstantPowerPan(double pan)
    {
        double p = (Math.Clamp(pan, -1.0, 1.0) + 1.0) * 0.5;
        return (Math.Cos(p * Math.PI * 0.5), Math.Sin(p * Math.PI * 0.5));
    }

    public static void UpsampleLinear(double[] src, double[] dst, int srcFrames, int factor)
    {
        for (int i = 0; i < srcFrames; i++)
        {
            double a = src[i];
            double b = i + 1 < srcFrames ? src[i + 1] : a;
            for (int f = 0; f < factor; f++)
                dst[i * factor + f] = a + (b - a) * ((double)f / factor);
        }
    }

    public static void DownsampleBox(double[] src, double[] dst, int dstFrames, int factor)
    {
        double inv = 1.0 / factor;
        for (int i = 0; i < dstFrames; i++)
        {
            double sum = 0.0;
            int baseIdx = i * factor;
            for (int f = 0; f < factor; f++) sum += src[baseIdx + f];
            dst[i] = sum * inv;
        }
    }

    /// <summary>
    /// High-quality Blackman-windowed Sinc sample-rate converter for audiophile import/export.
    /// </summary>
    public static AudioBufferObject ResampleBuffer(AudioBufferObject src, int targetRate, ResampleQuality quality = ResampleQuality.PolyphaseSincUltra)
    {
        if (src.SampleRate == targetRate || src.FrameCount == 0) return src.CloneBuffer();

        double ratio = (double)targetRate / src.SampleRate;
        int outFrames = Math.Max(1, (int)Math.Round(src.FrameCount * ratio));
        var dst = new AudioBufferObject(src.Channels, outFrames, targetRate, src.Name)
        {
            ColorHex = src.ColorHex,
            Metadata = new Dictionary<string, string>(src.Metadata, StringComparer.OrdinalIgnoreCase)
        };

        int halfTaps = quality switch
        {
            ResampleQuality.FastLinear => 1,
            ResampleQuality.PolyphaseSincMedium => 16,
            _ => 32
        };

        double cutoff = Math.Min(1.0, ratio) * 0.96;

        for (int ch = 0; ch < src.Channels; ch++)
        {
            var s = src.Samples[ch];
            var d = dst.Samples[ch];

            if (halfTaps == 1)
            {
                for (int i = 0; i < outFrames; i++)
                {
                    double pos = i / ratio;
                    int idx = (int)pos;
                    double frac = pos - idx;
                    double v0 = idx < s.Length ? s[idx] : 0.0;
                    double v1 = idx + 1 < s.Length ? s[idx + 1] : v0;
                    d[i] = v0 + (v1 - v0) * frac;
                }
                continue;
            }

            for (int i = 0; i < outFrames; i++)
            {
                double center = i / ratio;
                int cInt = (int)Math.Floor(center);
                double acc = 0.0;
                double wSum = 0.0;

                int kStart = Math.Max(0, cInt - halfTaps + 1);
                int kEnd = Math.Min(s.Length - 1, cInt + halfTaps);

                for (int k = kStart; k <= kEnd; k++)
                {
                    double x = center - k;
                    double sinc = Math.Abs(x) < 1e-9
                        ? cutoff
                        : Math.Sin(Math.PI * cutoff * x) / (Math.PI * x);
                    double norm = (x + halfTaps) / (2.0 * halfTaps);
                    double win = 0.42 - 0.5 * Math.Cos(2.0 * Math.PI * norm) + 0.08 * Math.Cos(4.0 * Math.PI * norm);
                    double w = sinc * win;
                    acc += s[k] * w;
                    wSum += w;
                }
                d[i] = wSum > 1e-9 ? acc / wSum : 0.0;
            }
        }
        return dst;
    }

    /// <summary>
    /// Quantizes 64-bit audio to integer bit depth with optional TPDF dither and psychoacoustic noise shaping.
    /// </summary>
    public static double QuantizeWithDither(double sample, int bits, DitherMode mode, ref double err1, ref double err2, Random rng)
    {
        double scale = Math.Pow(2.0, bits - 1) - 1.0;
        double lsb = 1.0 / scale;

        double shaped = mode switch
        {
            DitherMode.PowRNoiseShaped => sample - 0.65 * err1 + 0.25 * err2,
            DitherMode.ShibataNoiseShaped => sample - 0.88 * err1 + 0.42 * err2,
            _ => sample
        };

        double dither = mode == DitherMode.None
            ? 0.0
            : (rng.NextDouble() - rng.NextDouble()) * lsb;

        double quantized = Math.Round(Math.Clamp(shaped + dither, -1.0, 1.0) * scale) / scale;
        double err = quantized - shaped;
        err2 = err1;
        err1 = err;
        return quantized;
    }
}
