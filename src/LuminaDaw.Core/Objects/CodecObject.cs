using LuminaDaw.Core.Helpers;

namespace LuminaDaw.Core.Objects;

public enum ExportBitDepth { Int16 = 16, Int24 = 24, Float32 = 32, Float64 = 64 }
public enum DitherMode { None, Tpdf, PowRNoiseShaped, ShibataNoiseShaped }
public enum ResampleQuality { FastLinear, PolyphaseSincMedium, PolyphaseSincUltra }

public sealed class ExportOptionsObject
{
    public int TargetSampleRate { get; set; } = 48000;
    public ExportBitDepth BitDepth { get; set; } = ExportBitDepth.Int24;
    public DitherMode Dither { get; set; } = DitherMode.ShibataNoiseShaped;
    public ResampleQuality ResampleMode { get; set; } = ResampleQuality.PolyphaseSincUltra;
    public bool NormalizeLufs { get; set; } = true;
    public double TargetLufs { get; set; } = -14.0;
    public double TruePeakCeilingDb { get; set; } = -1.0;
    public bool WrapRemainderLoop { get; set; }
    public bool AutoTailDetect { get; set; } = true;
    public double TailThresholdDb { get; set; } = -84.0;
    public double MaxTailSeconds { get; set; } = 6.0;
    public bool ExportStemsThroughMaster { get; set; }
    public bool WriteDdpCueSheet { get; set; }
    public string IsrcCode { get; set; } = "US-LUM-26-00001";
    public string Artist { get; set; } = "Lumina Producer";
    public string Album { get; set; } = "Studio Session";
    public string Title { get; set; } = "Master Mix";
    public List<string> SimultaneousFormats { get; set; } = ["wav", "flac", "mp3"];
}

/// <summary>Abstract audio/project codec base class.</summary>
public abstract class CodecObject : DomainObject
{
    public abstract string FormatName { get; }
    public abstract string[] Extensions { get; }
    public abstract bool CanDecode { get; }
    public abstract bool CanEncode { get; }

    public virtual AudioBufferObject Decode(string filePath) =>
        throw new NotSupportedException($"{FormatName} does not support audio decode.");

    public virtual void Encode(AudioBufferObject buffer, string filePath, ExportOptionsObject options) =>
        throw new NotSupportedException($"{FormatName} does not support audio encode.");
}

/// <summary>Native zero-dependency RIFF WAV / RF64 / Broadcast WAV (BWF) 16/24/32f/64f codec.</summary>
public sealed class WavRf64Codec : CodecObject
{
    public override string FormatName => "WAV / RF64 / BWF";
    public override string[] Extensions => [".wav", ".bwf", ".rf64"];
    public override bool CanDecode => true;
    public override bool CanEncode => true;

    public WavRf64Codec() => Name = FormatName;

    public override AudioBufferObject Decode(string filePath) => AudioFileHelper.ReadWav(filePath);
    public override void Encode(AudioBufferObject buffer, string filePath, ExportOptionsObject options) =>
        AudioFileHelper.WriteWav(buffer, filePath, options);
}

/// <summary>Universal high-quality FFmpeg codec for FLAC, ALAC, WavPack, AIFF, CAF, MP3, AAC, OGG, Opus, DSD, and Video audio extraction.</summary>
public sealed class FfmpegUniversalCodec : CodecObject
{
    public override string FormatName => "FFmpeg Universal (FLAC/MP3/AAC/OGG/Opus/AIFF/ALAC/Video)";
    public override string[] Extensions => [".flac", ".mp3", ".aac", ".m4a", ".ogg", ".opus", ".aif", ".aiff", ".alac", ".wv", ".caf", ".dsf", ".mp4", ".mov", ".mkv", ".webm"];
    public override bool CanDecode => true;
    public override bool CanEncode => true;

    public FfmpegUniversalCodec() => Name = FormatName;

    public override AudioBufferObject Decode(string filePath) => AudioFileHelper.ReadViaFfmpeg(filePath);
    public override void Encode(AudioBufferObject buffer, string filePath, ExportOptionsObject options) =>
        AudioFileHelper.WriteViaFfmpeg(buffer, filePath, options);
}

/// <summary>Standard MIDI File Type 0/1 codec.</summary>
public sealed class MidiFileCodec : CodecObject
{
    public override string FormatName => "Standard MIDI File";
    public override string[] Extensions => [".mid", ".midi"];
    public override bool CanDecode => true;
    public override bool CanEncode => true;
    public MidiFileCodec() => Name = FormatName;
}

/// <summary>Open cross-DAW `.dawproject` XML/ZIP interchange codec.</summary>
public sealed class DawProjectCodec : CodecObject
{
    public override string FormatName => "DAWproject Open Interchange";
    public override string[] Extensions => [".dawproject"];
    public override bool CanDecode => true;
    public override bool CanEncode => true;
    public DawProjectCodec() => Name = FormatName;
}
