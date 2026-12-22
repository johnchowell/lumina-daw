using LuminaDaw.Core.Helpers;
using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Factories;

/// <summary>Factory constructing Audio, MIDI, Bus tracks, procedural audio stems, and starter studio projects.</summary>
public static class TrackFactory
{
    private static readonly string[] NeonPalette = ["#00B4FF", "#FF2E97", "#FFD60A", "#38BDF8", "#FF5CA8", "#FACC15"];
    private static int _colorIndex;

    public static AudioTrackObject CreateAudioTrack(string name, string? colorHex = null) => new()
    {
        Name = name,
        ColorHex = colorHex ?? NextColor(),
        Effects = [new ParametricEqEffect(), new DynamicsCompressorEffect()]
    };

    public static MidiTrackObject CreateMidiTrack(string name, SynthEngineObject? synth = null, string? colorHex = null) => new()
    {
        Name = name,
        ColorHex = colorHex ?? NextColor(),
        Instrument = synth ?? new PolySynthObject(name + " Synth"),
        Effects = [new ParametricEqEffect(), new AlgorithmicReverbEffect { DryWet = 0.22 }]
    };

    public static BusTrackObject CreateBusTrack(string name, string? colorHex = null) => new()
    {
        Name = name,
        ColorHex = colorHex ?? "#FB7185",
        Effects = [new DynamicsCompressorEffect { Name = "Bus Glue" }]
    };

    /// <summary>Builds a complete, musically rich starter project with audio waveforms, MIDI/MPE, FX, and version history.</summary>
    public static ProjectObject CreateStarterProject()
    {
        var project = new ProjectObject
        {
            Name = "Aurora Midnight Session",
            Bpm = 124.0,
            SampleRate = 48000,
            LoopStartBeat = 0.0,
            LoopEndBeat = 16.0,
            IsLoopEnabled = true,
            TotalBeats = 64.0
        };

        // 1. Drums MIDI Track (Synthesized Electronic Kit)
        var drumTrack = CreateMidiTrack("Pulse Drums", new DrumSynthObject(), "#FF2E97");
        drumTrack.VolumeDb = -2.0;
        drumTrack.Effects = [new TapeSaturationEffect { DryWet = 0.35 }, new DynamicsCompressorEffect()];
        var drumClip = new MidiClipObject { Name = "Euclidean Groove", StartBeat = 0, LengthBeats = 16, LoopLengthBeats = 4, ColorHex = "#FF2E97" };
        for (int b = 0; b < 4; b++) drumClip.AddNote(36, b, 0.25, 122); // Four-on-the-floor kick
        drumClip.AddNote(38, 1.0, 0.25, 114);
        drumClip.AddNote(38, 3.0, 0.25, 118);
        foreach (var hat in MidiFileHelper.GenerateEuclideanPattern(11, 16, 0.25, 42, 84))
        {
            hat.Chance = 0.92;
            drumClip.Notes.Add(hat);
        }
        drumTrack.Clips.Add(drumClip);

        // 2. Sub Bass MIDI Track
        var bassSynth = new PolySynthObject("Obsidian Bass", SynthWaveform.Saw)
        {
            CutoffHz = 680.0,
            AttackSeconds = 0.008,
            ReleaseSeconds = 0.18,
            DetuneCents = 8.0,
            MasterGain = 0.42
        };
        var bassTrack = CreateMidiTrack("Obsidian Bass", bassSynth, "#00B4FF");
        bassTrack.VolumeDb = -3.5;
        var bassClip = new MidiClipObject { Name = "Minor Pulse Bass", StartBeat = 0, LengthBeats = 16, LoopLengthBeats = 8, ColorHex = "#00B4FF" };
        int[] bassNotes = [45, 45, 48, 43, 41, 41, 43, 40]; // A2 C3 G2 F2 G2 E2
        for (int i = 0; i < bassNotes.Length; i++)
            bassClip.AddNote(bassNotes[i], i * 1.0, 0.75, 108);
        bassTrack.Clips.Add(bassClip);

        // 3. Prism Pluck Lead MIDI Track (with MPE pitch curve!)
        var leadSynth = new PolySynthObject("Prism Pluck", SynthWaveform.Supersaw)
        {
            CutoffHz = 3800.0,
            AttackSeconds = 0.006,
            DecaySeconds = 0.18,
            SustainLevel = 0.35,
            ReleaseSeconds = 0.42,
            MasterGain = 0.32
        };
        var leadTrack = CreateMidiTrack("Prism Lead", leadSynth, "#FFD60A");
        leadTrack.VolumeDb = -4.5;
        leadTrack.Effects.Add(new StereoDelayEffect { DryWet = 0.26 });
        leadTrack.Modulators.Add(new LfoModulatorObject
        {
            Name = "Filter Drift LFO",
            TargetEffectId = leadTrack.Effects[0].Id,
            TargetParameter = "HighGainDb",
            RateHz = 0.5,
            Depth = 1.5
        });
        var leadClip = new MidiClipObject { Name = "Arp Melody (MPE)", StartBeat = 0, LengthBeats = 16, LoopLengthBeats = 8, ColorHex = "#FFD60A" };
        (int pitch, double start, double len)[] melody =
        [
            (69, 0.0, 0.5), (72, 0.5, 0.5), (76, 1.0, 1.0), (79, 2.0, 0.5), (76, 2.5, 0.5), (72, 3.0, 1.0),
            (65, 4.0, 0.5), (69, 4.5, 0.5), (72, 5.0, 1.0), (74, 6.0, 0.75), (72, 7.0, 0.75)
        ];
        foreach (var (p, s, l) in melody)
        {
            var n = leadClip.AddNote(p, s, l, 100);
            if (l >= 0.75) n.MpePitchCurve = [(0.0, 0.0), (0.65, 0.0), (1.0, 0.25)];
        }
        leadTrack.Clips.Add(leadClip);

        // 4. Aurora Pad Audio Track (Procedural stereo audio stem so waveforms render live immediately!)
        var padTrack = CreateAudioTrack("Aurora Pad Stem", "#38BDF8");
        padTrack.VolumeDb = -6.0;
        var padBuffer = SynthesizePadBuffer(48000, 16, project.Bpm);
        var padClip = new AudioClipObject
        {
            Name = "Aurora Glass Chords.wav",
            StartBeat = 0,
            LengthBeats = 16,
            ColorHex = "#38BDF8",
            Buffer = padBuffer,
            WarpMarkerBeats = [0, 4, 8, 12],
            ClipEffects = [new ParametricEqEffect { Name = "Clip Air EQ" }]
        };
        padTrack.Clips.Add(padClip);

        // Add volume automation curve to pad track
        var autoLane = new AutomationLaneObject { Name = "Pad Swell", TargetParameter = "VolumeDb", ColorHex = "#FFD60A" };
        autoLane.Points.AddRange([
            new AutomationPointObject { Beat = 0, Value = -10.0 },
            new AutomationPointObject { Beat = 8, Value = -5.5 },
            new AutomationPointObject { Beat = 14, Value = -4.0 },
            new AutomationPointObject { Beat = 16, Value = -9.0 }
        ]);
        padTrack.AutomationLanes.Add(autoLane);

        // 5. Shimmer Texture Audio Track (2 clips + take lane)
        var fxTrack = CreateAudioTrack("Atmosphere & Vox", "#FF5CA8");
        fxTrack.VolumeDb = -8.5;
        var texBuffer = SynthesizeTextureBuffer(48000, 8, project.Bpm);
        fxTrack.Clips.Add(new AudioClipObject { Name = "Vocal Swell Take 1", StartBeat = 0, LengthBeats = 8, ColorHex = "#FF5CA8", Buffer = texBuffer, TakeLaneIndex = 0 });
        fxTrack.Clips.Add(new AudioClipObject { Name = "Vocal Swell Take 2", StartBeat = 8, LengthBeats = 8, ColorHex = "#FFD60A", Buffer = texBuffer, TakeLaneIndex = 1 });

        project.Tracks.AddRange([drumTrack, bassTrack, leadTrack, padTrack, fxTrack]);

        // Master Bus mastering chain
        project.MasterBus.Effects =
        [
            new ParametricEqEffect { Name = "Master Tone EQ" },
            new DynamicsCompressorEffect { Name = "Master Glue", DryWet = 0.65 },
            new TruePeakLimiterEffect { Name = "Master True-Peak Limiter" }
        ];

        // Reference track for loudness-matched A/B Control Room switching
        project.ReferenceTrack = SynthesizeReferenceBuffer(48000, 8, project.Bpm);

        // Initial Git-style commit & undo root
        string snap = UndoTreeHelper.CaptureSnapshotJson(project);
        var rootCommit = new ProjectCommitObject
        {
            Name = "Initial Mix",
            BranchName = "main",
            Message = "Initial 5-track Aurora Midnight starter arrangement",
            SnapshotJson = snap
        };
        project.Commits.Add(rootCommit);
        project.HeadCommitId = rootCommit.Id;

        var rootUndo = new UndoNodeObject { ActionSummary = "Project Created", SnapshotJson = snap, IsBookmarked = true };
        project.UndoTree.Add(rootUndo);
        project.ActiveUndoNodeId = rootUndo.Id;

        return project;
    }

    public static AudioBufferObject SynthesizePadBuffer(int sampleRate, double beats, double bpm)
    {
        int frames = (int)(beats * (60.0 / bpm) * sampleRate);
        var buf = new AudioBufferObject(2, frames, sampleRate, "Aurora Glass Chords");
        double[] chordHz = [220.0, 261.63, 329.63, 392.0, 493.88]; // Am9
        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / sampleRate;
            double swell = 0.55 + 0.45 * Math.Sin(t * Math.PI * 0.5);
            double env = Math.Min(1.0, t * 2.0) * Math.Min(1.0, (frames - i) / (sampleRate * 0.25));
            double l = 0.0, r = 0.0;
            for (int c = 0; c < chordHz.Length; c++)
            {
                double detune = 1.0 + (c - 2) * 0.0018;
                l += Math.Sin(2.0 * Math.PI * chordHz[c] * t);
                r += Math.Sin(2.0 * Math.PI * chordHz[c] * detune * t + c * 0.7);
            }
            buf.Samples[0][i] = (l / chordHz.Length) * 0.34 * swell * env;
            buf.Samples[1][i] = (r / chordHz.Length) * 0.34 * swell * env;
        }
        buf.EnsureMipmaps();
        return buf;
    }

    private static AudioBufferObject SynthesizeTextureBuffer(int sampleRate, double beats, double bpm)
    {
        int frames = (int)(beats * (60.0 / bpm) * sampleRate);
        var buf = new AudioBufferObject(2, frames, sampleRate, "Vocal Swell");
        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / sampleRate;
            double norm = (double)i / Math.Max(1, frames);
            double bell = Math.Sin(norm * Math.PI);
            double vibrato = 1.0 + 0.008 * Math.Sin(2.0 * Math.PI * 5.2 * t);
            double f = 440.0 * vibrato;
            double l = (Math.Sin(2.0 * Math.PI * f * t) + 0.45 * Math.Sin(2.0 * Math.PI * f * 2.0 * t)) * bell * 0.22;
            double r = (Math.Sin(2.0 * Math.PI * f * 1.003 * t + 0.4) + 0.45 * Math.Sin(2.0 * Math.PI * f * 1.5 * t)) * bell * 0.22;
            buf.Samples[0][i] = l;
            buf.Samples[1][i] = r;
        }
        buf.EnsureMipmaps();
        return buf;
    }

    private static AudioBufferObject SynthesizeReferenceBuffer(int sampleRate, double beats, double bpm)
    {
        var buf = SynthesizePadBuffer(sampleRate, beats, bpm);
        buf.Name = "Commercial Reference (-14 LUFS)";
        LoudnessHelper.NormalizeToLufsWithCeiling(buf, -14.0, -1.0);
        return buf;
    }

    private static string NextColor() => NeonPalette[_colorIndex++ % NeonPalette.Length];
}
