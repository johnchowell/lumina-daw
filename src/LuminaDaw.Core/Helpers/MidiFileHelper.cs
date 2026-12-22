using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Helpers;

/// <summary>
/// MIDI theory, Euclidean rhythm generator, conditional Logical Editor, and Standard MIDI File (.mid) I/O helper.
/// </summary>
public static class MidiFileHelper
{
    public static readonly Dictionary<string, int[]> Scales = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Major"] = [0, 2, 4, 5, 7, 9, 11],
        ["Minor"] = [0, 2, 3, 5, 7, 8, 10],
        ["Dorian"] = [0, 2, 3, 5, 7, 9, 10],
        ["Phrygian"] = [0, 1, 3, 5, 7, 8, 10],
        ["Pentatonic Minor"] = [0, 3, 5, 7, 10],
        ["Harmonic Minor"] = [0, 2, 3, 5, 7, 8, 11]
    };

    public static bool IsPitchInScale(int pitch, int root, string scaleName)
    {
        if (!Scales.TryGetValue(scaleName, out var intervals)) return true;
        int deg = ((pitch - root) % 12 + 12) % 12;
        return intervals.Contains(deg);
    }

    /// <summary>Bjorklund Euclidean rhythm generator creating evenly distributed pulse notes.</summary>
    public static List<MidiNoteObject> GenerateEuclideanPattern(int pulses, int steps, double stepLengthBeats, int pitch, int velocity = 108)
    {
        var result = new List<MidiNoteObject>();
        if (steps <= 0 || pulses <= 0) return result;
        pulses = Math.Min(pulses, steps);

        for (int i = 0; i < steps; i++)
        {
            if (((i * pulses) % steps) < pulses)
            {
                result.Add(new MidiNoteObject
                {
                    Pitch = pitch,
                    StartBeat = i * stepLengthBeats,
                    LengthBeats = stepLengthBeats * 0.85,
                    Velocity = i == 0 ? Math.Min(127, velocity + 12) : velocity
                });
            }
        }
        return result;
    }

    /// <summary>Cubase-style conditional Logical Editor transforming notes matching predicate rules.</summary>
    public static int ApplyLogicalTransform(
        MidiClipObject clip,
        Func<MidiNoteObject, bool> predicate,
        Action<MidiNoteObject> transform)
    {
        int count = 0;
        foreach (var note in clip.Notes)
        {
            if (!predicate(note)) continue;
            transform(note);
            count++;
        }
        if (count > 0) clip.Touch();
        return count;
    }

    /// <summary>Writes a Standard MIDI File (Type 1) from a MidiClipObject.</summary>
    public static void WriteStandardMidiFile(MidiClipObject clip, string filePath, double bpm = 120.0)
    {
        const int ppq = 480;
        var events = new List<(int Tick, byte[] Data)>();

        // Tempo meta event
        int usPerQuarter = (int)Math.Round(60_000_000.0 / Math.Max(20.0, bpm));
        events.Add((0, [0xFF, 0x51, 0x03, (byte)(usPerQuarter >> 16), (byte)((usPerQuarter >> 8) & 0xFF), (byte)(usPerQuarter & 0xFF)]));

        foreach (var n in clip.Notes)
        {
            int onTick = Math.Max(0, (int)Math.Round(n.StartBeat * ppq));
            int offTick = Math.Max(onTick + 1, (int)Math.Round(n.EndBeat * ppq));
            events.Add((onTick, [(byte)(0x90 | (n.Channel & 0x0F)), (byte)n.Pitch, (byte)n.Velocity]));
            events.Add((offTick, [(byte)(0x80 | (n.Channel & 0x0F)), (byte)n.Pitch, 0]));
        }

        events.Sort((a, b) => a.Tick.CompareTo(b.Tick));

        using var trackMs = new MemoryStream();
        int prevTick = 0;
        foreach (var ev in events)
        {
            WriteVlq(trackMs, Math.Max(0, ev.Tick - prevTick));
            trackMs.Write(ev.Data, 0, ev.Data.Length);
            prevTick = ev.Tick;
        }
        // End of track
        WriteVlq(trackMs, 0);
        trackMs.Write([0xFF, 0x2F, 0x00]);
        byte[] trackBytes = trackMs.ToArray();

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        using var fs = File.Create(filePath);
        using var bw = new BinaryWriter(fs);

        bw.Write("MThd"u8);
        WriteBigEndian32(bw, 6);
        WriteBigEndian16(bw, 0); // format 0 single track
        WriteBigEndian16(bw, 1);
        WriteBigEndian16(bw, (ushort)ppq);

        bw.Write("MTrk"u8);
        WriteBigEndian32(bw, (uint)trackBytes.Length);
        bw.Write(trackBytes);
    }

    private static void WriteVlq(Stream s, int value)
    {
        uint v = (uint)value;
        var buf = new Stack<byte>();
        buf.Push((byte)(v & 0x7F));
        while ((v >>= 7) > 0) buf.Push((byte)((v & 0x7F) | 0x80));
        while (buf.Count > 0) s.WriteByte(buf.Pop());
    }

    private static void WriteBigEndian16(BinaryWriter bw, ushort v) { bw.Write((byte)(v >> 8)); bw.Write((byte)(v & 0xFF)); }
    private static void WriteBigEndian32(BinaryWriter bw, uint v) { bw.Write((byte)(v >> 24)); bw.Write((byte)((v >> 16) & 0xFF)); bw.Write((byte)((v >> 8) & 0xFF)); bw.Write((byte)(v & 0xFF)); }
}
