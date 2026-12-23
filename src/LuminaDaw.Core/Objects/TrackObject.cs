using System.Text.Json.Serialization;
using LuminaDaw.Core.Helpers;

namespace LuminaDaw.Core.Objects;

/// <summary>
/// Abstract base class for Audio, MIDI, Bus, and Master tracks.
/// Centralizes mixer controls, FX processing, modulation, automation, and metering.
/// </summary>
public abstract class TrackObject : DomainObject
{
    public abstract string TrackKind { get; }

    public double VolumeDb { get; set; } = -3.0;
    public double Pan { get; set; } = 0.0; // -1..+1
    public double PreGainDb { get; set; } = 0.0;
    public bool IsMuted { get; set; }
    public bool IsSolo { get; set; }
    public bool IsArmed { get; set; }
    public bool PhaseInvert { get; set; }
    public bool IsFrozen { get; set; }
    public bool IsDisabled { get; set; }
    public string RoutedBusId { get; set; } = "MASTER";

    public List<EffectNodeObject> Effects { get; set; } = new();
    public List<ModulatorObject> Modulators { get; set; } = new();
    public List<AutomationLaneObject> AutomationLanes { get; set; } = new();
    public Dictionary<string, double> Sends { get; set; } = new();

    [JsonIgnore] public double PeakLeft { get; set; }
    [JsonIgnore] public double PeakRight { get; set; }
    [JsonIgnore] public double RmsLeft { get; set; }
    [JsonIgnore] public double RmsRight { get; set; }

    /// <summary>Template method: renders source audio, applies pre-gain, FX chain, automation, pan, volume, and metering.</summary>
    public void ProcessTrackBlock(
        double[] outLeft, double[] outRight, int frames, int sampleRate,
        double startBeat, double beatsPerSample, double timeSeconds, bool anySoloActive)
    {
        Array.Clear(outLeft, 0, frames);
        Array.Clear(outRight, 0, frames);

        if (IsDisabled || IsMuted || (anySoloActive && !IsSolo && TrackKind != "Bus"))
        {
            PeakLeft *= 0.85;
            PeakRight *= 0.85;
            RmsLeft *= 0.85;
            RmsRight *= 0.85;
            return;
        }

        RenderSource(outLeft, outRight, frames, sampleRate, startBeat, beatsPerSample);

        double preGain = DspMathHelper.DbToLinear(PreGainDb) * (PhaseInvert ? -1.0 : 1.0);
        if (Math.Abs(preGain - 1.0) > 1e-6)
        {
            for (int i = 0; i < frames; i++)
            {
                outLeft[i] *= preGain;
                outRight[i] *= preGain;
            }
        }

        // Apply active modulators non-destructively (zero runaway parameter drift!)
        double inLevel = 0.0;
        for (int i = 0; i < frames; i++)
            inLevel = Math.Max(inLevel, Math.Max(Math.Abs(outLeft[i]), Math.Abs(outRight[i])));

        for (int e = 0; e < Effects.Count; e++) Effects[e].ClearModulationOffsets();

        for (int m = 0; m < Modulators.Count; m++)
        {
            var mod = Modulators[m];
            if (!mod.IsEnabled) continue;
            double delta = mod.Evaluate(timeSeconds, inLevel);
            for (int e = 0; e < Effects.Count; e++)
            {
                if (Effects[e].Id == mod.TargetEffectId)
                {
                    Effects[e].AddModulationOffset(mod.TargetParameter, delta);
                    break;
                }
            }
        }

        for (int e = 0; e < Effects.Count; e++)
            Effects[e].ProcessBlock(outLeft, outRight, frames, sampleRate);

        double volDb = VolumeDb;
        double panVal = Pan;
        foreach (var lane in AutomationLanes)
        {
            var val = lane.Evaluate(startBeat);
            if (!val.HasValue) continue;
            if (lane.TargetParameter.Equals("VolumeDb", StringComparison.OrdinalIgnoreCase)) volDb = val.Value;
            else if (lane.TargetParameter.Equals("Pan", StringComparison.OrdinalIgnoreCase)) panVal = Math.Clamp(val.Value, -1.0, 1.0);
        }

        double gain = DspMathHelper.DbToLinear(volDb);
        (double panL, double panR) = DspMathHelper.ConstantPowerPan(panVal);
        double gL = gain * panL;
        double gR = gain * panR;

        double pkL = 0.0, pkR = 0.0, sqL = 0.0, sqR = 0.0;
        for (int i = 0; i < frames; i++)
        {
            double l = outLeft[i] * gL;
            double r = outRight[i] * gR;
            outLeft[i] = l;
            outRight[i] = r;
            double al = Math.Abs(l), ar = Math.Abs(r);
            if (al > pkL) pkL = al;
            if (ar > pkR) pkR = ar;
            sqL += l * l;
            sqR += r * r;
        }

        PeakLeft = Math.Max(pkL, PeakLeft * 0.88);
        PeakRight = Math.Max(pkR, PeakRight * 0.88);
        RmsLeft = Math.Sqrt(sqL / Math.Max(1, frames));
        RmsRight = Math.Sqrt(sqR / Math.Max(1, frames));
    }

    protected virtual void RenderSource(double[] left, double[] right, int frames, int sampleRate, double startBeat, double beatsPerSample) { }
}

/// <summary>Audio track playing AudioClipObjects with per-clip gain, fades, pitch, reverse, and object-based FX.</summary>
public sealed class AudioTrackObject : TrackObject
{
    public override string TrackKind => "Audio";
    public List<AudioClipObject> Clips { get; set; } = new();
    public int InputChannelIndex { get; set; }
    public string? PhaseLockedGroupId { get; set; }

    private double[] _clipL = Array.Empty<double>();
    private double[] _clipR = Array.Empty<double>();

    protected override void RenderSource(double[] left, double[] right, int frames, int sampleRate, double startBeat, double beatsPerSample)
    {
        double endBeat = startBeat + frames * beatsPerSample;
        if (_clipL.Length < frames) { _clipL = new double[frames]; _clipR = new double[frames]; }

        foreach (var clip in Clips)
        {
            if (clip.IsMuted || !clip.IsCompActive || clip.Buffer is null || clip.Buffer.FrameCount == 0) continue;
            if (clip.EndBeat <= startBeat || clip.StartBeat >= endBeat) continue;

            Array.Clear(_clipL, 0, frames);
            Array.Clear(_clipR, 0, frames);

            var buf = clip.Buffer;
            var srcL = buf.Samples[0];
            var srcR = buf.Channels > 1 ? buf.Samples[1] : srcL;
            double pitchRatio = Math.Pow(2.0, clip.PitchSemitones / 12.0) * ((double)buf.SampleRate / sampleRate);
            double samplesPerBeat = 1.0 / Math.Max(1e-9, beatsPerSample);

            for (int i = 0; i < frames; i++)
            {
                double beat = startBeat + i * beatsPerSample;
                double localBeat = beat - clip.StartBeat;
                if (localBeat < 0 || localBeat >= clip.LengthBeats) continue;

                double env = clip.EvaluateFadeGain(localBeat);
                double srcPos = clip.SourceOffsetFrames + localBeat * samplesPerBeat * pitchRatio;
                if (clip.IsReversed) srcPos = buf.FrameCount - 1 - srcPos;

                int idx = (int)srcPos;
                if (idx < 0 || idx >= buf.FrameCount - 1) continue;
                double frac = srcPos - idx;
                _clipL[i] = (srcL[idx] + (srcL[idx + 1] - srcL[idx]) * frac) * env;
                _clipR[i] = (srcR[idx] + (srcR[idx + 1] - srcR[idx]) * frac) * env;
            }

            foreach (var objFx in clip.ClipEffects)
                objFx.ProcessBlock(_clipL, _clipR, frames, sampleRate);

            for (int i = 0; i < frames; i++)
            {
                left[i] += _clipL[i];
                right[i] += _clipR[i];
            }
        }
    }
}

/// <summary>MIDI/Instrument track with built-in SynthEngineObject, generative probability, ratchets, and MPE.</summary>
public sealed class MidiTrackObject : TrackObject
{
    public override string TrackKind => "MIDI";
    public List<MidiClipObject> Clips { get; set; } = new();
    public double MidiOffsetMs { get; set; }
    public string ExpressionMapName { get; set; } = "Default";

    [JsonIgnore]
    public SynthEngineObject Instrument { get; set; } = new PolySynthObject();

    private readonly Dictionary<long, int> _activeNotePitch = new();
    private readonly Random _chanceRng = new(1337);

    public void ResetPlaybackState()
    {
        _activeNotePitch.Clear();
        Instrument.AllNotesOff();
    }

    protected override void RenderSource(double[] left, double[] right, int frames, int sampleRate, double startBeat, double beatsPerSample)
    {
        double blockBeats = frames * beatsPerSample;
        double endBeat = startBeat + blockBeats;

        for (int cIdx = 0; cIdx < Clips.Count; cIdx++)
        {
            var clip = Clips[cIdx];
            if (clip.IsMuted || clip.EndBeat <= startBeat || clip.StartBeat >= endBeat) continue;
            double loopLen = clip.IsLoopEnabled && clip.LoopLengthBeats > 0.25 ? clip.LoopLengthBeats : clip.LengthBeats;

            for (int nIdx = 0; nIdx < clip.Notes.Count; nIdx++)
            {
                var note = clip.Notes[nIdx];
                if (note.IsMuted) continue;
                int loopIndex = (int)Math.Floor(Math.Max(0, startBeat - clip.StartBeat) / loopLen);
                double noteAbsStart = clip.StartBeat + loopIndex * loopLen + (note.StartBeat % loopLen);
                double noteAbsEnd = Math.Min(clip.StartBeat + (loopIndex + 1) * loopLen - 1e-4, noteAbsStart + note.LengthBeats);
                long key = ((long)cIdx << 32) | ((long)nIdx << 12) | (uint)(loopIndex & 0xFFF);

                if (noteAbsStart >= startBeat && noteAbsStart < endBeat && !_activeNotePitch.ContainsKey(key))
                {
                    if (note.Chance >= 0.999 || _chanceRng.NextDouble() <= note.Chance)
                    {
                        Instrument.NoteOn(note.Pitch, note.Velocity, note.EvaluateMpePitch(0.0));
                        _activeNotePitch[key] = note.Pitch;
                    }
                }
                if (noteAbsEnd >= startBeat && noteAbsEnd < endBeat && _activeNotePitch.Remove(key, out int playingPitch))
                {
                    Instrument.NoteOff(playingPitch);
                }
            }
        }

        Instrument.RenderBlock(left, right, frames, sampleRate);
    }
}

/// <summary>Summing Bus, Master, or Control Room track.</summary>
public sealed class BusTrackObject : TrackObject
{
    public override string TrackKind => "Bus";
    public bool IsMaster { get; set; }
    public bool MonoCheck { get; set; }
    public bool DimActive { get; set; }
    public double DimDb { get; set; } = -15.0;
    public bool ReferenceSolo { get; set; }
}
