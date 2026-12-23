using System.Diagnostics;
using System.Text;
using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Helpers;

/// <summary>
/// High-quality audio I/O helper supporting native RIFF/RF64/BWF WAV (16/24/32f/64f),
/// FFmpeg universal codec bridge (FLAC/MP3/AAC/OGG/Opus/AIFF/ALAC/Video), Wrap Remainder, Auto-Tail, and DDP CUE sheets.
/// </summary>
public static class AudioFileHelper
{
    public static AudioBufferObject ReadWav(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        using var br = new BinaryReader(fs);

        string riff = Encoding.ASCII.GetString(br.ReadBytes(4));
        if (riff is not ("RIFF" or "RF64")) throw new InvalidDataException($"Not a RIFF/RF64 WAV file: {filePath}");
        br.ReadUInt32(); // file size
        string wave = Encoding.ASCII.GetString(br.ReadBytes(4));
        if (wave != "WAVE") throw new InvalidDataException("Missing WAVE header.");

        int audioFormat = 1, channels = 2, sampleRate = 48000, bitsPerSample = 16;
        byte[]? dataBytes = null;
        var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        while (fs.Position + 8 <= fs.Length)
        {
            string chunkId = Encoding.ASCII.GetString(br.ReadBytes(4));
            uint chunkSize = br.ReadUInt32();
            long nextPos = fs.Position + chunkSize + (chunkSize & 1);

            if (chunkId == "fmt ")
            {
                audioFormat = br.ReadUInt16();
                channels = br.ReadUInt16();
                sampleRate = br.ReadInt32();
                br.ReadInt32(); // byte rate
                br.ReadUInt16(); // block align
                bitsPerSample = br.ReadUInt16();
                if (audioFormat == 0xFFFE && chunkSize >= 40)
                {
                    br.ReadUInt16(); // cbSize
                    br.ReadUInt16(); // valid bits
                    br.ReadUInt32(); // channel mask
                    audioFormat = br.ReadUInt16(); // subformat tag
                }
            }
            else if (chunkId == "bext")
            {
                byte[] bext = br.ReadBytes((int)Math.Min(chunkSize, 602));
                metadata["BWF_Description"] = Encoding.ASCII.GetString(bext, 0, Math.Min(256, bext.Length)).TrimEnd('\0');
            }
            else if (chunkId == "data")
            {
                dataBytes = br.ReadBytes((int)Math.Min(chunkSize, fs.Length - fs.Position));
            }

            if (nextPos <= fs.Length) fs.Position = nextPos;
            else break;
        }

        if (dataBytes is null) throw new InvalidDataException("WAV file has no data chunk.");
        int bytesPerSample = Math.Max(1, bitsPerSample / 8);
        int frames = dataBytes.Length / (bytesPerSample * Math.Max(1, channels));
        var buffer = new AudioBufferObject(channels, frames, sampleRate, Path.GetFileNameWithoutExtension(filePath))
        {
            Metadata = metadata
        };

        int offset = 0;
        for (int f = 0; f < frames; f++)
        {
            for (int c = 0; c < channels; c++)
            {
                double val = (audioFormat, bitsPerSample) switch
                {
                    (3, 32) => BitConverter.ToSingle(dataBytes, offset),
                    (3, 64) => BitConverter.ToDouble(dataBytes, offset),
                    (_, 16) => BitConverter.ToInt16(dataBytes, offset) / 32768.0,
                    (_, 24) => ReadInt24(dataBytes, offset) / 8388608.0,
                    (_, 32) => BitConverter.ToInt32(dataBytes, offset) / 2147483648.0,
                    _ => 0.0
                };
                buffer.Samples[c][f] = val;
                offset += bytesPerSample;
            }
        }
        return buffer;
    }

    public static void WriteWav(AudioBufferObject source, string filePath, ExportOptionsObject options)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        var buffer = source.SampleRate != options.TargetSampleRate
            ? DspMathHelper.ResampleBuffer(source, options.TargetSampleRate, options.ResampleMode)
            : source;

        int channels = buffer.Channels;
        int frames = buffer.FrameCount;
        int bits = (int)options.BitDepth;
        bool isFloat = options.BitDepth is ExportBitDepth.Float32 or ExportBitDepth.Float64;
        int bytesPerSample = bits / 8;
        long dataSize = (long)frames * channels * bytesPerSample;
        bool useRf64 = dataSize > uint.MaxValue - 1024;

        using var fs = File.Create(filePath);
        using var bw = new BinaryWriter(fs);

        // Write Broadcast WAV (BWF) BEXT chunk + standard fmt + data
        byte[] bextPayload = BuildBextChunk(options);
        long riffPayload = 4 + (8 + bextPayload.Length) + (8 + 16) + (8 + dataSize);

        bw.Write(Encoding.ASCII.GetBytes(useRf64 ? "RF64" : "RIFF"));
        bw.Write(useRf64 ? uint.MaxValue : (uint)Math.Min(uint.MaxValue, riffPayload));
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));

        bw.Write(Encoding.ASCII.GetBytes("bext"));
        bw.Write((uint)bextPayload.Length);
        bw.Write(bextPayload);

        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write((uint)16);
        bw.Write((ushort)(isFloat ? 3 : 1));
        bw.Write((ushort)channels);
        bw.Write(buffer.SampleRate);
        bw.Write(buffer.SampleRate * channels * bytesPerSample);
        bw.Write((ushort)(channels * bytesPerSample));
        bw.Write((ushort)bits);

        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write((uint)Math.Min(uint.MaxValue, dataSize));

        var rng = new Random(777);
        var err1 = new double[channels];
        var err2 = new double[channels];

        for (int f = 0; f < frames; f++)
        {
            for (int c = 0; c < channels; c++)
            {
                double s = buffer.Samples[c][f];
                if (options.BitDepth == ExportBitDepth.Float32)
                    bw.Write((float)s);
                else if (options.BitDepth == ExportBitDepth.Float64)
                    bw.Write(s);
                else if (options.BitDepth == ExportBitDepth.Int16)
                {
                    double q = DspMathHelper.QuantizeWithDither(s, 16, options.Dither, ref err1[c], ref err2[c], rng);
                    bw.Write((short)Math.Clamp(Math.Round(q * 32767.0), short.MinValue, short.MaxValue));
                }
                else // Int24
                {
                    double q = DspMathHelper.QuantizeWithDither(s, 24, options.Dither, ref err1[c], ref err2[c], rng);
                    int v = (int)Math.Clamp(Math.Round(q * 8388607.0), -8388608, 8388607);
                    bw.Write((byte)(v & 0xFF));
                    bw.Write((byte)((v >> 8) & 0xFF));
                    bw.Write((byte)((v >> 16) & 0xFF));
                }
            }
        }
    }

    public static AudioBufferObject ReadViaFfmpeg(string filePath, int targetSampleRate = 48000)
    {
        string tempWav = Path.Combine(Path.GetTempPath(), $"lumina_dec_{Guid.NewGuid():N}.wav");
        try
        {
            RunFfmpeg(["-y", "-i", filePath, "-vn", "-ar", targetSampleRate.ToString(), "-ac", "2", "-c:a", "pcm_f32le", tempWav]);
            var buf = ReadWav(tempWav);
            buf.Name = Path.GetFileNameWithoutExtension(filePath);
            return buf;
        }
        finally
        {
            if (File.Exists(tempWav)) File.Delete(tempWav);
        }
    }

    public static void WriteViaFfmpeg(AudioBufferObject buffer, string filePath, ExportOptionsObject options)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        string tempWav = Path.Combine(Path.GetTempPath(), $"lumina_enc_{Guid.NewGuid():N}.wav");
        try
        {
            var tempOpts = new ExportOptionsObject
            {
                TargetSampleRate = options.TargetSampleRate,
                BitDepth = options.BitDepth,
                Dither = options.Dither,
                ResampleMode = options.ResampleMode,
                Artist = options.Artist,
                Album = options.Album,
                Title = options.Title,
                IsrcCode = options.IsrcCode
            };
            WriteWav(buffer, tempWav, tempOpts);

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            var args = new List<string> { "-y", "-i", tempWav };
            switch (ext)
            {
                case ".flac":
                    args.AddRange(["-c:a", "flac", "-compression_level", "8"]);
                    break;
                case ".mp3":
                    args.AddRange(["-c:a", "libmp3lame", "-b:a", "320k"]);
                    break;
                case ".aac":
                case ".m4a":
                    args.AddRange(["-c:a", "aac", "-b:a", "256k"]);
                    break;
                case ".ogg":
                    args.AddRange(["-c:a", "libvorbis", "-q:a", "8"]);
                    break;
                case ".opus":
                    args.AddRange(["-c:a", "libopus", "-b:a", "192k"]);
                    break;
                case ".aif":
                case ".aiff":
                    args.AddRange(["-c:a", options.BitDepth == ExportBitDepth.Int16 ? "pcm_s16be" : "pcm_s24be"]);
                    break;
                case ".wv":
                    args.AddRange(["-c:a", "wavpack"]);
                    break;
                default:
                    args.AddRange(["-c:a", "pcm_s24le"]);
                    break;
            }

            args.AddRange(["-metadata", $"title={options.Title}", "-metadata", $"artist={options.Artist}", "-metadata", $"album={options.Album}", "-metadata", $"ISRC={options.IsrcCode}", filePath]);
            RunFfmpeg(args);
        }
        finally
        {
            if (File.Exists(tempWav)) File.Delete(tempWav);
        }
    }

    /// <summary>Wraps reverb/delay tail past loopFrames seamlessly back into the beginning of the loop.</summary>
    public static AudioBufferObject ApplyWrapRemainder(AudioBufferObject fullWithTail, int loopFrames)
    {
        int outFrames = Math.Min(loopFrames, fullWithTail.FrameCount);
        var wrapped = new AudioBufferObject(fullWithTail.Channels, outFrames, fullWithTail.SampleRate, fullWithTail.Name);
        for (int c = 0; c < fullWithTail.Channels; c++)
        {
            var src = fullWithTail.Samples[c];
            var dst = wrapped.Samples[c];
            for (int i = 0; i < outFrames; i++) dst[i] = src[i];
            for (int i = outFrames; i < src.Length; i++)
                dst[(i - outFrames) % outFrames] += src[i];
        }
        return wrapped;
    }

    /// <summary>Finds the last frame above thresholdDb for automatic reverb/delay tail trimming.</summary>
    public static AudioBufferObject TrimTailToThreshold(AudioBufferObject src, int minFrames, double thresholdDb)
    {
        double threshLin = DspMathHelper.DbToLinear(thresholdDb);
        int lastActive = Math.Min(src.FrameCount, minFrames);
        for (int i = src.FrameCount - 1; i >= lastActive; i--)
        {
            double peak = 0.0;
            for (int c = 0; c < src.Channels; c++)
                peak = Math.Max(peak, Math.Abs(src.Samples[c][i]));
            if (peak >= threshLin)
            {
                lastActive = Math.Min(src.FrameCount, i + (int)(src.SampleRate * 0.05));
                break;
            }
        }
        var trimmed = new AudioBufferObject(src.Channels, lastActive, src.SampleRate, src.Name);
        for (int c = 0; c < src.Channels; c++)
            Array.Copy(src.Samples[c], trimmed.Samples[c], lastActive);
        return trimmed;
    }

    /// <summary>Writes a mastering DDP / CD-Text CUE descriptor with ISRC code.</summary>
    public static void WriteDdpCueSheet(string wavPath, ExportOptionsObject options)
    {
        string cuePath = Path.ChangeExtension(wavPath, ".cue");
        var sb = new StringBuilder();
        sb.AppendLine($"PERFORMER \"{options.Artist}\"");
        sb.AppendLine($"TITLE \"{options.Album}\"");
        sb.AppendLine($"FILE \"{Path.GetFileName(wavPath)}\" WAVE");
        sb.AppendLine("  TRACK 01 AUDIO");
        sb.AppendLine($"    TITLE \"{options.Title}\"");
        sb.AppendLine($"    PERFORMER \"{options.Artist}\"");
        sb.AppendLine($"    ISRC {options.IsrcCode.Replace("-", "")}");
        sb.AppendLine("    INDEX 01 00:00:00");
        File.WriteAllText(cuePath, sb.ToString());
    }

    private static int ReadInt24(byte[] data, int offset)
    {
        int v = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
        return (v & 0x800000) != 0 ? v | unchecked((int)0xFF000000) : v;
    }

    private static byte[] BuildBextChunk(ExportOptionsObject options)
    {
        var bytes = new byte[602];
        WriteAsciiFixed(bytes, 0, 256, $"{options.Title} - {options.Artist}");
        WriteAsciiFixed(bytes, 256, 32, "LuminaDAW 1.0");
        WriteAsciiFixed(bytes, 288, 32, options.IsrcCode);
        WriteAsciiFixed(bytes, 320, 10, DateTime.UtcNow.ToString("yyyy-MM-dd"));
        WriteAsciiFixed(bytes, 330, 8, DateTime.UtcNow.ToString("HH:mm:ss"));
        return bytes;
    }

    private static void WriteAsciiFixed(byte[] dst, int offset, int maxLen, string text)
    {
        byte[] src = Encoding.ASCII.GetBytes(text);
        Array.Copy(src, 0, dst, offset, Math.Min(src.Length, maxLen));
    }

    private static void RunFfmpeg(IEnumerable<string> argList)
    {
        var psi = new ProcessStartInfo("ffmpeg")
        {
            RedirectStandardError = true,
            RedirectStandardOutput = false,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string a in argList) psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to launch ffmpeg.");
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit(30_000);
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"ffmpeg failed (exit {proc.ExitCode}): {stderr[..Math.Min(300, stderr.Length)]}");
    }
}
