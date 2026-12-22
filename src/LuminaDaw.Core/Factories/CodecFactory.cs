using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Factories;

/// <summary>Factory selecting the optimal audio, MIDI, or cross-DAW codec by file extension.</summary>
public static class CodecFactory
{
    private static readonly List<CodecObject> Registered =
    [
        new WavRf64Codec(),
        new FfmpegUniversalCodec(),
        new MidiFileCodec(),
        new DawProjectCodec()
    ];

    public static IReadOnlyList<CodecObject> GetAllCodecs() => Registered;

    public static CodecObject ResolveForPath(string filePath)
    {
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext)) ext = ".wav";
        return Registered.FirstOrDefault(c => c.Extensions.Contains(ext)) ?? Registered[0];
    }

    public static CodecObject ResolveForFormat(string formatName)
    {
        string ext = formatName.StartsWith('.') ? formatName.ToLowerInvariant() : "." + formatName.ToLowerInvariant();
        return ResolveForPath("output" + ext);
    }
}
