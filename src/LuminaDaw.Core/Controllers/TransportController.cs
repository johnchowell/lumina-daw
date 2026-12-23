using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Controllers;

/// <summary>Controls playback transport, loop boundaries, metronome, BPM, and sample-accurate playhead.</summary>
public sealed class TransportController : BaseController
{
    public ProjectObject Project { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool IsRecording { get; private set; }
    public bool MetronomeEnabled { get; set; }
    public double CurrentBeat { get; private set; }
    public double ElapsedTimeSeconds { get; private set; }

    public TransportController(ProjectObject project)
    {
        Project = project;
    }

    public void AttachProject(ProjectObject project)
    {
        Project = project;
        CurrentBeat = 0.0;
        ElapsedTimeSeconds = 0.0;
        RaiseStateChanged();
    }

    public void Play()
    {
        IsPlaying = true;
        RaiseStateChanged();
    }

    public void Pause()
    {
        IsPlaying = false;
        foreach (var mt in Project.Tracks.OfType<MidiTrackObject>()) mt.ResetPlaybackState();
        RaiseStateChanged();
    }

    public void TogglePlay()
    {
        if (IsPlaying) Pause();
        else Play();
    }

    public void Stop()
    {
        IsPlaying = false;
        IsRecording = false;
        CurrentBeat = Project.IsLoopEnabled ? Project.LoopStartBeat : 0.0;
        foreach (var mt in Project.Tracks.OfType<MidiTrackObject>()) mt.ResetPlaybackState();
        RaiseStateChanged();
    }

    public void ToggleRecord()
    {
        IsRecording = !IsRecording;
        if (IsRecording && !IsPlaying) IsPlaying = true;
        RaiseStateChanged();
    }

    public void ToggleLoop()
    {
        Project.IsLoopEnabled = !Project.IsLoopEnabled;
        RaiseStateChanged();
    }

    public void SetBpm(double bpm)
    {
        Project.Bpm = Math.Clamp(bpm, 30.0, 300.0);
        RaiseStateChanged();
    }

    public void SeekBeat(double beat)
    {
        CurrentBeat = Math.Clamp(beat, 0.0, Project.TotalBeats);
        foreach (var mt in Project.Tracks.OfType<MidiTrackObject>()) mt.ResetPlaybackState();
        RaiseStateChanged();
    }

    /// <summary>Advances the playhead from the real-time audio callback.</summary>
    public double AdvanceByFrames(int frames, int sampleRate)
    {
        double startBeat = CurrentBeat;
        if (!IsPlaying) return startBeat;

        double seconds = (double)frames / Math.Max(1, sampleRate);
        ElapsedTimeSeconds += seconds;
        double deltaBeats = seconds * (Project.Bpm / 60.0);
        double next = CurrentBeat + deltaBeats;

        if (Project.IsLoopEnabled && Project.LoopEndBeat > Project.LoopStartBeat && next >= Project.LoopEndBeat)
        {
            next = Project.LoopStartBeat + ((next - Project.LoopStartBeat) % (Project.LoopEndBeat - Project.LoopStartBeat));
            foreach (var mt in Project.Tracks.OfType<MidiTrackObject>()) mt.ResetPlaybackState();
        }
        else if (next >= Project.TotalBeats)
        {
            next = 0.0;
            IsPlaying = false;
        }

        CurrentBeat = next;
        return startBeat;
    }

    public string FormatTimecode()
    {
        int bar = (int)(CurrentBeat / Math.Max(1, Project.TimeSigNumerator)) + 1;
        double beatInBar = (CurrentBeat % Math.Max(1, Project.TimeSigNumerator)) + 1.0;
        int wholeBeat = (int)beatInBar;
        int ticks = (int)((beatInBar - wholeBeat) * 960);
        return $"{bar:000}:{wholeBeat:00}:{ticks:000}";
    }
}
