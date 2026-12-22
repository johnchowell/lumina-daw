using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Helpers;

public sealed record ProjectSnapshotDto(
    string Name,
    double Bpm,
    double LoopStartBeat,
    double LoopEndBeat,
    List<TrackSnapshotDto> Tracks);

public sealed record TrackSnapshotDto(
    string Id,
    string Name,
    string Kind,
    double VolumeDb,
    double Pan,
    bool IsMuted,
    bool IsSolo,
    int EffectCount,
    int NoteOrClipCount);

/// <summary>
/// Git-style project snapshot, diffing, partial track rollback, and `.dawproject` open interchange helper.
/// </summary>
public static class UndoTreeHelper
{
    public static string CaptureSnapshotJson(ProjectObject project)
    {
        var dto = new ProjectSnapshotDto(
            project.Name,
            project.Bpm,
            project.LoopStartBeat,
            project.LoopEndBeat,
            project.Tracks.Select(t => new TrackSnapshotDto(
                t.Id,
                t.Name,
                t.TrackKind,
                Math.Round(t.VolumeDb, 2),
                Math.Round(t.Pan, 2),
                t.IsMuted,
                t.IsSolo,
                t.Effects.Count,
                t is MidiTrackObject mt ? mt.Clips.Sum(c => c.Notes.Count) :
                t is AudioTrackObject at ? at.Clips.Count : 0)).ToList());

        return JsonSerializer.Serialize(dto, DomainObject.SharedJsonOptions);
    }

    public static List<string> ComputeDiffLines(string fromSnapshotJson, string toSnapshotJson)
    {
        var diffs = new List<string>();
        var a = JsonSerializer.Deserialize<ProjectSnapshotDto>(fromSnapshotJson, DomainObject.SharedJsonOptions);
        var b = JsonSerializer.Deserialize<ProjectSnapshotDto>(toSnapshotJson, DomainObject.SharedJsonOptions);
        if (a is null || b is null) return diffs;

        if (Math.Abs(a.Bpm - b.Bpm) > 0.01)
            diffs.Add($"Tempo: {a.Bpm:F1} BPM -> {b.Bpm:F1} BPM");

        var aMap = a.Tracks.ToDictionary(t => t.Id);
        var bMap = b.Tracks.ToDictionary(t => t.Id);

        foreach (var t in b.Tracks)
        {
            if (!aMap.TryGetValue(t.Id, out var prev))
            {
                diffs.Add($"+ Track added: {t.Name} ({t.Kind})");
                continue;
            }
            if (Math.Abs(prev.VolumeDb - t.VolumeDb) > 0.05)
                diffs.Add($"~ {t.Name} Volume: {prev.VolumeDb:F1} dB -> {t.VolumeDb:F1} dB");
            if (Math.Abs(prev.Pan - t.Pan) > 0.02)
                diffs.Add($"~ {t.Name} Pan: {prev.Pan:F2} -> {t.Pan:F2}");
            if (prev.IsMuted != t.IsMuted)
                diffs.Add($"~ {t.Name} Mute: {prev.IsMuted} -> {t.IsMuted}");
            if (prev.EffectCount != t.EffectCount)
                diffs.Add($"~ {t.Name} FX count: {prev.EffectCount} -> {t.EffectCount}");
            if (prev.NoteOrClipCount != t.NoteOrClipCount)
                diffs.Add($"~ {t.Name} Events: {prev.NoteOrClipCount} -> {t.NoteOrClipCount}");
        }

        foreach (var t in a.Tracks)
        {
            if (!bMap.ContainsKey(t.Id))
                diffs.Add($"- Track removed: {t.Name}");
        }

        if (diffs.Count == 0) diffs.Add("No track or mixer differences.");
        return diffs;
    }

    public static bool RollbackSingleTrack(ProjectObject project, string snapshotJson, string trackId)
    {
        var snap = JsonSerializer.Deserialize<ProjectSnapshotDto>(snapshotJson, DomainObject.SharedJsonOptions);
        var saved = snap?.Tracks.FirstOrDefault(t => t.Id == trackId);
        var target = project.Tracks.FirstOrDefault(t => t.Id == trackId);
        if (saved is null || target is null) return false;

        target.VolumeDb = saved.VolumeDb;
        target.Pan = saved.Pan;
        target.IsMuted = saved.IsMuted;
        target.IsSolo = saved.IsSolo;
        target.Touch();
        return true;
    }

    /// <summary>Exports an open cross-DAW `.dawproject` archive (metadata.xml + project.xml).</summary>
    public static void ExportDawProject(ProjectObject project, string filePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        if (File.Exists(filePath)) File.Delete(filePath);

        using var zip = ZipFile.Open(filePath, ZipArchiveMode.Create);

        var metaXml = new XDocument(
            new XElement("MetaData",
                new XElement("Title", project.Name),
                new XElement("Application", new XAttribute("name", "LuminaDAW"), new XAttribute("version", "1.0.0"))));

        var tracksEl = new XElement("Structure");
        foreach (var t in project.Tracks)
        {
            tracksEl.Add(new XElement("Track",
                new XAttribute("id", t.Id),
                new XAttribute("name", t.Name),
                new XAttribute("contentType", t.TrackKind.ToLowerInvariant()),
                new XAttribute("color", t.ColorHex),
                new XElement("Channel",
                    new XAttribute("volume", DspMathHelper.DbToLinear(t.VolumeDb).ToString("F4")),
                    new XAttribute("pan", t.Pan.ToString("F3")),
                    new XAttribute("mute", t.IsMuted.ToString().ToLowerInvariant()))));
        }

        var projXml = new XDocument(
            new XElement("Project",
                new XAttribute("version", "1.0"),
                new XElement("Application", new XAttribute("name", "LuminaDAW"), new XAttribute("version", "1.0.0")),
                new XElement("Transport",
                    new XElement("Tempo", new XAttribute("value", project.Bpm.ToString("F2")), new XAttribute("unit", "bpm")),
                    new XElement("TimeSignature",
                        new XAttribute("numerator", project.TimeSigNumerator),
                        new XAttribute("denominator", project.TimeSigDenominator))),
                tracksEl));

        WriteZipText(zip, "metadata.xml", metaXml.ToString());
        WriteZipText(zip, "project.xml", projXml.ToString());
    }

    private static void WriteZipText(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
        sw.Write(content);
    }
}
