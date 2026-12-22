namespace LuminaDaw.Core.Objects;

/// <summary>
/// Multi-channel 64-bit audio buffer with precomputed peak mipmaps for 120 FPS GPU waveform rendering.
/// </summary>
public sealed class AudioBufferObject : DomainObject
{
    private const int MipBlockSize = 256;
    private float[]? _peakMin;
    private float[]? _peakMax;

    public int SampleRate { get; set; } = 48000;
    public int Channels => Samples.Length;
    public int FrameCount => Samples.Length > 0 ? Samples[0].Length : 0;
    public double DurationSeconds => SampleRate > 0 ? (double)FrameCount / SampleRate : 0.0;
    public double[][] Samples { get; set; } = Array.Empty<double[]>();
    public Dictionary<string, string> Metadata { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public AudioBufferObject()
    {
        Name = "AudioBuffer";
    }

    public AudioBufferObject(int channels, int frameCount, int sampleRate, string name = "AudioBuffer")
    {
        Name = name;
        SampleRate = sampleRate;
        Samples = new double[Math.Max(1, channels)][];
        for (int c = 0; c < Samples.Length; c++)
            Samples[c] = new double[Math.Max(0, frameCount)];
    }

    public void InvalidateMipmaps()
    {
        _peakMin = null;
        _peakMax = null;
    }

    public void EnsureMipmaps()
    {
        if (_peakMin is not null && _peakMax is not null) return;
        int blocks = Math.Max(1, (FrameCount + MipBlockSize - 1) / MipBlockSize);
        _peakMin = new float[blocks];
        _peakMax = new float[blocks];
        if (FrameCount == 0 || Channels == 0) return;

        var ch0 = Samples[0];
        var ch1 = Channels > 1 ? Samples[1] : ch0;

        for (int b = 0; b < blocks; b++)
        {
            int start = b * MipBlockSize;
            int end = Math.Min(FrameCount, start + MipBlockSize);
            double minV = 0.0, maxV = 0.0;
            for (int i = start; i < end; i++)
            {
                double s = 0.5 * (ch0[i] + ch1[i]);
                if (s < minV) minV = s;
                if (s > maxV) maxV = s;
            }
            _peakMin[b] = (float)minV;
            _peakMax[b] = (float)maxV;
        }
    }

    public (float Min, float Max) GetPeakRange(int startFrame, int endFrame)
    {
        if (FrameCount == 0 || Channels == 0) return (0f, 0f);
        startFrame = Math.Clamp(startFrame, 0, FrameCount - 1);
        endFrame = Math.Clamp(endFrame, startFrame + 1, FrameCount);

        if (endFrame - startFrame >= MipBlockSize * 2)
        {
            EnsureMipmaps();
            int bStart = startFrame / MipBlockSize;
            int bEnd = Math.Min(_peakMin!.Length - 1, endFrame / MipBlockSize);
            float minV = 0f, maxV = 0f;
            for (int b = bStart; b <= bEnd; b++)
            {
                if (_peakMin[b] < minV) minV = _peakMin[b];
                if (_peakMax![b] > maxV) maxV = _peakMax[b];
            }
            return (minV, maxV);
        }

        var ch0 = Samples[0];
        var ch1 = Channels > 1 ? Samples[1] : ch0;
        double sMin = 0.0, sMax = 0.0;
        for (int i = startFrame; i < endFrame; i++)
        {
            double s = 0.5 * (ch0[i] + ch1[i]);
            if (s < sMin) sMin = s;
            if (s > sMax) sMax = s;
        }
        return ((float)sMin, (float)sMax);
    }

    public AudioBufferObject CloneBuffer()
    {
        var copy = new AudioBufferObject(Channels, FrameCount, SampleRate, Name)
        {
            ColorHex = ColorHex,
            Metadata = new Dictionary<string, string>(Metadata, StringComparer.OrdinalIgnoreCase)
        };
        for (int c = 0; c < Channels; c++)
            Array.Copy(Samples[c], copy.Samples[c], FrameCount);
        return copy;
    }
}
