namespace LuminaDaw.Core.Helpers;

/// <summary>
/// Real-time Radix-2 FFT spectrum analyzer and stereo phase correlation helper for GPU meters.
/// </summary>
public static class FftHelper
{
    public static void ComputeLogBands(double[] circularRing, int writeOffset, float[] outBandsDb, double[] scratchRe, double[] scratchIm)
    {
        int fftSize = Math.Min(circularRing.Length, Math.Min(scratchRe.Length, scratchIm.Length));
        if (outBandsDb.Length == 0 || fftSize < 64) return;

        // Unwrap circular ring buffer chronologically so Hann window has zero seam discontinuity
        for (int i = 0; i < fftSize; i++)
        {
            int srcIdx = (writeOffset + i) % fftSize;
            double hann = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (fftSize - 1)));
            scratchRe[i] = circularRing[srcIdx] * hann;
            scratchIm[i] = 0.0;
        }

        Radix2Fft(scratchRe, scratchIm, fftSize);

        int half = fftSize / 2;
        int bands = outBandsDb.Length;
        for (int b = 0; b < bands; b++)
        {
            double f0 = Math.Pow(half, (double)b / bands);
            double f1 = Math.Pow(half, (double)(b + 1) / bands);
            int i0 = Math.Clamp((int)Math.Floor(f0), 1, half - 1);
            int i1 = Math.Clamp((int)Math.Ceiling(f1), i0 + 1, half);

            double maxMag = 0.0;
            for (int k = i0; k < i1; k++)
            {
                double mag = Math.Sqrt(scratchRe[k] * scratchRe[k] + scratchIm[k] * scratchIm[k]) / (fftSize * 0.25);
                if (mag > maxMag) maxMag = mag;
            }
            float db = (float)Math.Clamp(DspMathHelper.LinearToDb(maxMag), -78.0, 0.0);
            outBandsDb[b] = outBandsDb[b] * 0.68f + db * 0.32f;
        }
    }

    public static double ComputePhaseCorrelation(double[] left, double[] right, int frames)
    {
        double dot = 0.0, eL = 0.0, eR = 0.0;
        for (int i = 0; i < frames; i++)
        {
            dot += left[i] * right[i];
            eL += left[i] * left[i];
            eR += right[i] * right[i];
        }
        double denom = Math.Sqrt(eL * eR);
        return denom > 1e-12 ? Math.Clamp(dot / denom, -1.0, 1.0) : 1.0;
    }

    private static void Radix2Fft(double[] re, double[] im, int n)
    {
        int j = 0;
        for (int i = 1; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2.0 * Math.PI / len;
            double wLenRe = Math.Cos(ang);
            double wLenIm = Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                double wRe = 1.0, wIm = 0.0;
                for (int k = 0; k < len / 2; k++)
                {
                    int u = i + k;
                    int v = i + k + len / 2;
                    double tRe = re[v] * wRe - im[v] * wIm;
                    double tIm = re[v] * wIm + im[v] * wRe;
                    re[v] = re[u] - tRe;
                    im[v] = im[u] - tIm;
                    re[u] += tRe;
                    im[u] += tIm;
                    double nextRe = wRe * wLenRe - wIm * wLenIm;
                    wIm = wRe * wLenIm + wIm * wLenRe;
                    wRe = nextRe;
                }
            }
        }
    }
}
