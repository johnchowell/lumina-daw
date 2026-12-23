using LuminaDaw.Core.Factories;
using LuminaDaw.Core.Helpers;
using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Controllers;

/// <summary>
/// Manages tracks, effects, modulators, Git-style commits/branches/diff/rollback, persistent undo tree, and `.dawproject` exchange.
/// </summary>
public sealed class ProjectController : BaseController
{
    public ProjectObject Project { get; private set; }
    public TrackObject? SelectedTrack { get; private set; }
    public EffectNodeObject? SelectedEffect { get; private set; }

    public ProjectController(ProjectObject project)
    {
        Project = project;
        SelectedTrack = project.Tracks.FirstOrDefault();
        SelectedEffect = SelectedTrack?.Effects.FirstOrDefault();
    }

    public void SelectTrack(TrackObject? track)
    {
        SelectedTrack = track;
        SelectedEffect = track?.Effects.FirstOrDefault();
        RaiseStateChanged();
    }

    public void SelectEffect(EffectNodeObject? fx)
    {
        SelectedEffect = fx;
        RaiseStateChanged();
    }

    public TrackObject AddAudioTrack(string? name = null)
    {
        var track = TrackFactory.CreateAudioTrack(name ?? $"Audio {Project.Tracks.Count + 1}");
        Project.Tracks.Add(track);
        SelectTrack(track);
        RecordUndo($"Added audio track '{track.Name}'", track.Id);
        return track;
    }

    public TrackObject AddMidiTrack(string? name = null)
    {
        var track = TrackFactory.CreateMidiTrack(name ?? $"Synth {Project.Tracks.Count + 1}");
        var clip = new MidiClipObject { Name = "New Pattern", StartBeat = 0, LengthBeats = 8, LoopLengthBeats = 4, ColorHex = track.ColorHex };
        clip.AddNote(60, 0, 0.5, 100);
        clip.AddNote(64, 1, 0.5, 100);
        clip.AddNote(67, 2, 0.5, 100);
        track.Clips.Add(clip);
        Project.Tracks.Add(track);
        SelectTrack(track);
        RecordUndo($"Added MIDI track '{track.Name}'", track.Id);
        return track;
    }

    public void AddEffectToSelectedTrack(string effectName)
    {
        var target = SelectedTrack ?? Project.MasterBus;
        var fx = EffectFactory.CreateEffect(effectName);
        target.Effects.Add(fx);
        SelectedEffect = fx;
        RecordUndo($"Inserted {fx.Name} on {target.Name}", target.Id);
        RaiseStateChanged();
    }

    public void RemoveEffectFromSelectedTrack(EffectNodeObject fx)
    {
        var target = SelectedTrack ?? Project.MasterBus;
        if (!target.Effects.Remove(fx)) return;
        if (SelectedEffect?.Id == fx.Id) SelectedEffect = target.Effects.FirstOrDefault();
        RecordUndo($"Removed {fx.Name} from {target.Name}", target.Id);
        RaiseStateChanged();
    }

    public void AddModulatorToSelectedEffect(string kind)
    {
        var target = SelectedTrack ?? Project.MasterBus;
        if (SelectedEffect is null) return;
        var mod = EffectFactory.CreateModulator(kind);
        mod.TargetEffectId = SelectedEffect.Id;
        mod.TargetParameter = SelectedEffect.ParameterSpecs.FirstOrDefault()?.Key
                              ?? SelectedEffect.Parameters.Keys.FirstOrDefault()
                              ?? "GainDb";
        target.Modulators.Add(mod);
        RecordUndo($"Attached {mod.Name} to {SelectedEffect.Name}", target.Id);
        RaiseStateChanged();
    }

    public void RemoveModulatorFromSelectedTrack(ModulatorObject mod)
    {
        var target = SelectedTrack ?? Project.MasterBus;
        if (!target.Modulators.Remove(mod)) return;
        RecordUndo($"Removed {mod.Name} from {target.Name}", target.Id);
        RaiseStateChanged();
    }

    public AudioClipObject ImportAudioFileToTrack(string filePath, AudioTrackObject? targetTrack = null)
    {
        var codec = CodecFactory.ResolveForPath(filePath);
        var buffer = codec.Decode(filePath);
        buffer.EnsureMipmaps();

        if (targetTrack is null)
        {
            targetTrack = TrackFactory.CreateAudioTrack(Path.GetFileNameWithoutExtension(filePath));
            Project.Tracks.Add(targetTrack);
        }

        double beatsLen = Math.Max(1.0, buffer.DurationSeconds * (Project.Bpm / 60.0));
        var clip = new AudioClipObject
        {
            Name = Path.GetFileName(filePath),
            SourceFilePath = filePath,
            StartBeat = 0.0,
            LengthBeats = beatsLen,
            ColorHex = targetTrack.ColorHex,
            Buffer = buffer
        };
        targetTrack.Clips.Add(clip);
        SelectTrack(targetTrack);
        RecordUndo($"Imported audio '{clip.Name}'", targetTrack.Id);
        return clip;
    }

    // --- Git-Style Project Version Control ---

    public ProjectCommitObject Commit(string message)
    {
        string snap = UndoTreeHelper.CaptureSnapshotJson(Project);
        var commit = new ProjectCommitObject
        {
            Name = message.Length > 28 ? message[..28] : message,
            ParentCommitId = Project.HeadCommitId,
            BranchName = Project.ActiveBranch,
            Message = string.IsNullOrWhiteSpace(message) ? "Mix checkpoint" : message.Trim(),
            SnapshotJson = snap
        };
        Project.Commits.Add(commit);
        Project.HeadCommitId = commit.Id;
        RaiseStateChanged();
        return commit;
    }

    public ProjectCommitObject CreateBranch(string branchName)
    {
        string clean = string.IsNullOrWhiteSpace(branchName) ? $"mix-{Project.Commits.Count + 1}" : branchName.Trim();
        Project.ActiveBranch = clean;
        return Commit($"Created branch '{clean}'");
    }

    public List<string> DiffWorkingAgainstCommit(string commitId)
    {
        var commit = Project.Commits.FirstOrDefault(c => c.Id == commitId);
        if (commit is null) return ["Commit not found."];
        string current = UndoTreeHelper.CaptureSnapshotJson(Project);
        return UndoTreeHelper.ComputeDiffLines(commit.SnapshotJson, current);
    }

    public bool RollbackSingleTrackToCommit(string commitId, string trackId)
    {
        var commit = Project.Commits.FirstOrDefault(c => c.Id == commitId);
        if (commit is null) return false;
        bool ok = UndoTreeHelper.RollbackSingleTrack(Project, commit.SnapshotJson, trackId);
        if (ok)
        {
            RecordUndo($"Rolled back track {trackId} to commit {commit.Id[..6]}", trackId);
            RaiseStateChanged();
        }
        return ok;
    }

    // --- Persistent Branching Undo Tree ---

    public UndoNodeObject RecordUndo(string actionSummary, string? trackId = null)
    {
        var node = new UndoNodeObject
        {
            ParentNodeId = Project.ActiveUndoNodeId,
            ActionSummary = actionSummary,
            AffectedTrackId = trackId,
            SnapshotJson = UndoTreeHelper.CaptureSnapshotJson(Project)
        };
        Project.UndoTree.Add(node);
        Project.ActiveUndoNodeId = node.Id;
        RaiseStateChanged();
        return node;
    }

    public bool Undo()
    {
        var current = Project.UndoTree.FirstOrDefault(n => n.Id == Project.ActiveUndoNodeId);
        if (current?.ParentNodeId is null) return false;
        var parent = Project.UndoTree.FirstOrDefault(n => n.Id == current.ParentNodeId);
        if (parent is null) return false;

        foreach (var t in Project.Tracks)
            UndoTreeHelper.RollbackSingleTrack(Project, parent.SnapshotJson, t.Id);

        Project.ActiveUndoNodeId = parent.Id;
        RaiseStateChanged();
        return true;
    }

    public bool Redo()
    {
        var child = Project.UndoTree.LastOrDefault(n => n.ParentNodeId == Project.ActiveUndoNodeId);
        if (child is null) return false;
        foreach (var t in Project.Tracks)
            UndoTreeHelper.RollbackSingleTrack(Project, child.SnapshotJson, t.Id);
        Project.ActiveUndoNodeId = child.Id;
        RaiseStateChanged();
        return true;
    }

    public void ExportDawProject(string path) => UndoTreeHelper.ExportDawProject(Project, path);
}
