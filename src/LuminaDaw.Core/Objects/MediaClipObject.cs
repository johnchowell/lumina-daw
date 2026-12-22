using System.Text.Json.Serialization;

namespace LuminaDaw.Core.Objects;

public enum TimeStretchAlgorithm
{
    TransientDrums,
    Polyphonic,
    MonophonicVocal,
    VarispeedTape
}

/// <summary>
/// Abstract base class for timeline clips with per-clip gain, fades, and object-based FX.
/// </summary>
public abstract class MediaClipObject : DomainObject
{
    public double StartBeat { get; set; }
    public double LengthBeats { get; set; } = 4.0;
    public double EndBeat => StartBeat + LengthBeats;
    public double GainDb { get; set; } = 0.0;
    public double FadeInBeats { get; set; } = 0.02;
    public double FadeOutBeats { get; set; } = 0.02;
    public bool IsMuted { get; set; }

    /// <summary>Object-based per-clip FX chain.</summary>
    public List<EffectNodeObject> ClipEffects { get; set; } = new();

    /// <summary>Per-clip aux send levels keyed by Bus Track ID.</summary>
    public Dictionary<string, double> ClipSends { get; set; } = new();

    public double EvaluateFadeGain(double localBeat)
    {
        if (IsMuted || localBeat < 0 || localBeat >= LengthBeats) return 0.0;
        double g = 1.0;
        if (FadeInBeats > 1e-6 && localBeat < FadeInBeats)
            g *= Math.Sin((localBeat / FadeInBeats) * (Math.PI * 0.5));
        double remaining = LengthBeats - localBeat;
        if (FadeOutBeats > 1e-6 && remaining < FadeOutBeats)
            g *= Math.Sin((remaining / FadeOutBeats) * (Math.PI * 0.5));
        return g * Math.Pow(10.0, GainDb / 20.0);
    }
}

/// <summary>
/// Audio clip with non-destructive warp markers, pitch/time settings, and take-lane support.
/// </summary>
public sealed class AudioClipObject : MediaClipObject
{
    public string SourceFilePath { get; set; } = string.Empty;
    public int SourceOffsetFrames { get; set; }
    public double PitchSemitones { get; set; }
    public bool IsReversed { get; set; }
    public TimeStretchAlgorithm StretchMode { get; set; } = TimeStretchAlgorithm.Polyphonic;
    public int TakeLaneIndex { get; set; }
    public bool IsCompActive { get; set; } = true;
    public List<double> WarpMarkerBeats { get; set; } = new();

    [JsonIgnore]
    public AudioBufferObject? Buffer { get; set; }
}

/// <summary>
/// Individual MIDI/MPE note with probability, ratchets, and inline per-note pitch curve.
/// </summary>
public sealed class MidiNoteObject : DomainObject
{
    private static readonly string[] NoteNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    public int Pitch { get; set; } = 60;
    public double StartBeat { get; set; }
    public double LengthBeats { get; set; } = 0.5;
    public double EndBeat => StartBeat + LengthBeats;
    public int Velocity { get; set; } = 100;
    public int Channel { get; set; } = 0;

    /// <summary>Generative trigger probability in [0, 1].</summary>
    public double Chance { get; set; } = 1.0;

    /// <summary>Subdivision ratchet repeat count (1 = normal note).</summary>
    public int Ratchets { get; set; } = 1;

    /// <summary>Inline MPE per-note pitch bend offsets (normalized time 0..1 -> semitones).</summary>
    public List<(double NormTime, double Semitones)> MpePitchCurve { get; set; } = new();

    public double MpePressure { get; set; } = 0.5;
    public double MpeTimbre { get; set; } = 0.5;
    public bool IsMuted { get; set; }

    public string NoteLabel => $"{NoteNames[Math.Clamp(Pitch, 0, 127) % 12]}{(Math.Clamp(Pitch, 0, 127) / 12) - 1}";

    public double EvaluateMpePitch(double normTime)
    {
        if (MpePitchCurve.Count == 0) return 0.0;
        if (MpePitchCurve.Count == 1) return MpePitchCurve[0].Semitones;
        normTime = Math.Clamp(normTime, 0.0, 1.0);
        for (int i = 0; i < MpePitchCurve.Count - 1; i++)
        {
            var a = MpePitchCurve[i];
            var b = MpePitchCurve[i + 1];
            if (normTime >= a.NormTime && normTime <= b.NormTime)
            {
                double t = (normTime - a.NormTime) / Math.Max(1e-6, b.NormTime - a.NormTime);
                return a.Semitones + (b.Semitones - a.Semitones) * t;
            }
        }
        return MpePitchCurve[^1].Semitones;
    }
}

/// <summary>
/// MIDI clip with polymetric looping, scale context, and generative note storage.
/// </summary>
public sealed class MidiClipObject : MediaClipObject
{
    public List<MidiNoteObject> Notes { get; set; } = new();
    public double LoopLengthBeats { get; set; } = 4.0;
    public bool IsLoopEnabled { get; set; } = true;
    public int ScaleRoot { get; set; } = 0; // C
    public string ScaleName { get; set; } = "Minor";

    public MidiNoteObject AddNote(int pitch, double startBeat, double lengthBeats, int velocity = 100)
    {
        var note = new MidiNoteObject
        {
            Pitch = Math.Clamp(pitch, 0, 127),
            StartBeat = Math.Max(0, startBeat),
            LengthBeats = Math.Max(0.0625, lengthBeats),
            Velocity = Math.Clamp(velocity, 1, 127),
            ColorHex = ColorHex
        };
        Notes.Add(note);
        Touch();
        return note;
    }
}
