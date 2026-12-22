using LuminaDaw.Core.Factories;
using LuminaDaw.Core.Helpers;
using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Controllers;

/// <summary>
/// Routes MIDI 1.0/2.0/MPE and QWERTY input into active instrument tracks and provides Piano Roll composition tools.
/// </summary>
public sealed class MidiController : BaseController
{
    private readonly ProjectController _projectCtrl;
    private readonly TransportController _transport;
    public VirtualKeyboardMidiDriver MidiDriver { get; }
    public List<MidiEventMessage> RetrospectiveBuffer { get; } = new();
    public int OctaveOffset { get; set; } = 4; // C4

    public MidiController(ProjectController projectCtrl, TransportController transport)
    {
        _projectCtrl = projectCtrl;
        _transport = transport;
        MidiDriver = MidiDriverFactory.CreateDefault();
        MidiDriver.MessageReceived += OnMidiReceived;
    }

    private void OnMidiReceived(MidiEventMessage msg)
    {
        RetrospectiveBuffer.Add(msg);
        if (RetrospectiveBuffer.Count > 512) RetrospectiveBuffer.RemoveAt(0);

        var target = _projectCtrl.SelectedTrack as MidiTrackObject
                     ?? _projectCtrl.Project.Tracks.OfType<MidiTrackObject>().FirstOrDefault();
        if (target is null) return;

        if (msg.IsNoteOn)
        {
            target.Instrument.NoteOn(msg.Data1, msg.Data2);
            if (_transport.IsRecording && target.Clips.FirstOrDefault() is { } clip)
            {
                double localBeat = Math.Max(0, _transport.CurrentBeat - clip.StartBeat);
                clip.AddNote(msg.Data1, Math.Round(localBeat * 4.0) / 4.0, 0.5, msg.Data2);
            }
        }
        else if (msg.IsNoteOff)
        {
            target.Instrument.NoteOff(msg.Data1);
        }
        RaiseStateChanged();
    }

    public void TriggerPreviewNote(int pitch, bool noteOn, int velocity = 104)
    {
        if (noteOn) MidiDriver.InjectNoteOn(pitch, velocity);
        else MidiDriver.InjectNoteOff(pitch);
    }

    public int ApplyEuclideanToActiveClip(int pulses, int steps, int pitch)
    {
        var clip = GetActiveMidiClip();
        if (clip is null) return 0;
        var notes = MidiFileHelper.GenerateEuclideanPattern(pulses, steps, 0.25, pitch);
        clip.Notes.AddRange(notes);
        RaiseStateChanged();
        return notes.Count;
    }

    public int ApplyHumanizeTransform()
    {
        var clip = GetActiveMidiClip();
        if (clip is null) return 0;
        var rng = new Random(99);
        int count = MidiFileHelper.ApplyLogicalTransform(clip,
            n => !n.IsMuted,
            n =>
            {
                n.Velocity = Math.Clamp(n.Velocity + rng.Next(-12, 13), 24, 127);
                n.StartBeat = Math.Max(0, n.StartBeat + (rng.NextDouble() - 0.5) * 0.03);
            });
        RaiseStateChanged();
        return count;
    }

    public MidiClipObject? GetActiveMidiClip()
    {
        if (_projectCtrl.SelectedTrack is MidiTrackObject mt)
            return mt.Clips.FirstOrDefault();
        return _projectCtrl.Project.Tracks.OfType<MidiTrackObject>().FirstOrDefault()?.Clips.FirstOrDefault();
    }

    public override void Dispose() => MidiDriver.Dispose();
}
