using System.Text.Json.Serialization;

namespace LuminaDaw.Core.Objects;

/// <summary>Immutable Git-style project snapshot commit stored inside the project.</summary>
public sealed class ProjectCommitObject : DomainObject
{
    public string? ParentCommitId { get; set; }
    public string BranchName { get; set; } = "main";
    public string Message { get; set; } = "Initial commit";
    public string SnapshotJson { get; set; } = string.Empty;
}

/// <summary>Node in a persistent branching undo history tree.</summary>
public sealed class UndoNodeObject : DomainObject
{
    public string? ParentNodeId { get; set; }
    public string ActionSummary { get; set; } = "Edit";
    public string? AffectedTrackId { get; set; }
    public bool IsBookmarked { get; set; }
    public string SnapshotJson { get; set; } = string.Empty;
}

/// <summary>Root DAW project entity containing tracks, buses, transport, versioning, and reference audio.</summary>
public sealed class ProjectObject : DomainObject
{
    public double Bpm { get; set; } = 124.0;
    public int TimeSigNumerator { get; set; } = 4;
    public int TimeSigDenominator { get; set; } = 4;
    public int SampleRate { get; set; } = 48000;
    public double LoopStartBeat { get; set; } = 0.0;
    public double LoopEndBeat { get; set; } = 16.0;
    public bool IsLoopEnabled { get; set; } = true;
    public double TotalBeats { get; set; } = 64.0;

    public List<TrackObject> Tracks { get; set; } = new();
    public BusTrackObject MasterBus { get; set; } = new() { Id = "MASTER", Name = "Master Out", IsMaster = true, VolumeDb = 0.0, ColorHex = "#FF2E97" };

    public string ActiveBranch { get; set; } = "main";
    public string? HeadCommitId { get; set; }
    public List<ProjectCommitObject> Commits { get; set; } = new();
    public List<UndoNodeObject> UndoTree { get; set; } = new();
    public string? ActiveUndoNodeId { get; set; }

    public Dictionary<string, string> SessionNotes { get; set; } = new();

    [JsonIgnore]
    public AudioBufferObject? ReferenceTrack { get; set; }
    public double ReferenceTargetLufs { get; set; } = -14.0;
}
