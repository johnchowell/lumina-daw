using Web.Library.Siql;

namespace LuminaDaw.Core.Helpers;

public sealed record SampleCatalogEntry(string Id, string Name, string Category, double Bpm, string MusicalKey, string FilePath, string Tags);

/// <summary>
/// SiQL-backed sample and preset catalog (uses Web.Library.Siql, single writer per folder, never SQLite).
/// </summary>
public sealed class SampleLibraryHelper : IDisposable
{
    private readonly SiqlDatabase _db;
    private readonly List<SampleCatalogEntry> _cache = new();

    public SampleLibraryHelper(string databaseFolder)
    {
        _db = new SiqlDatabase(databaseFolder, new SiqlDatabaseOptions { OwnerOnly = true, ExclusiveLock = true });
        EnsureSchema();
        ReloadCache();
    }

    private void EnsureSchema()
    {
        var tables = _db.Execute("SHOW TABLES");
        bool exists = tables.Rows.Any(r => r.Count > 0 && string.Equals(SiqlValue.Str(r[0]), "samples", StringComparison.OrdinalIgnoreCase));
        if (!exists)
        {
            _db.Execute("CREATE TABLE samples (id TEXT, name TEXT, category TEXT, bpm FLOAT, musical_key TEXT, file_path TEXT, tags TEXT)");
            SeedStarterCatalog();
        }
    }

    private void SeedStarterCatalog()
    {
        AddEntry(new SampleCatalogEntry("smp_kick_01", "Sub Analog Kick", "Drums", 124, "C", "builtin://drums/kick", "punchy sub electronic"));
        AddEntry(new SampleCatalogEntry("smp_snare_01", "Crisp Studio Snare", "Drums", 124, "G", "builtin://drums/snare", "snappy tight acoustic"));
        AddEntry(new SampleCatalogEntry("smp_pad_01", "Aurora Glass Pad", "Synths", 124, "A Minor", "builtin://synth/pad", "ambient lush stereo"));
        AddEntry(new SampleCatalogEntry("smp_bass_01", "Obsidian Reese Bass", "Bass", 124, "A Minor", "builtin://synth/bass", "warm dark analog"));
        AddEntry(new SampleCatalogEntry("smp_arp_01", "Prism Pluck Arp", "Synths", 124, "A Minor", "builtin://synth/arp", "bright melodic pluck"));
        AddEntry(new SampleCatalogEntry("smp_fx_01", "Nebula Riser Sweep", "FX", 124, "C", "builtin://fx/riser", "transition atmospheric"));
    }

    public void AddEntry(SampleCatalogEntry entry)
    {
        string sql = $"INSERT INTO samples (id, name, category, bpm, musical_key, file_path, tags) VALUES (" +
                     $"{SiqlValue.Of(entry.Id)}, {SiqlValue.Of(entry.Name)}, {SiqlValue.Of(entry.Category)}, " +
                     $"{entry.Bpm.ToString(System.Globalization.CultureInfo.InvariantCulture)}, " +
                     $"{SiqlValue.Of(entry.MusicalKey)}, {SiqlValue.Of(entry.FilePath)}, {SiqlValue.Of(entry.Tags)})";
        _db.Execute(sql);
        _cache.Add(entry);
    }

    public IReadOnlyList<SampleCatalogEntry> Search(string? query = null, string? category = null)
    {
        IEnumerable<SampleCatalogEntry> q = _cache;
        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
            q = q.Where(e => e.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(query))
        {
            string needle = query.Trim();
            q = q.Where(e =>
                e.Name.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                e.Tags.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                e.MusicalKey.Contains(needle, StringComparison.OrdinalIgnoreCase));
        }
        return q.ToList();
    }

    public void ReloadCache()
    {
        _cache.Clear();
        var rows = _db.Select("SELECT id, name, category, bpm, musical_key, file_path, tags FROM samples");
        foreach (var row in rows)
        {
            if (row.Count < 7) continue;
            double bpm = row[3] is not null
                ? Convert.ToDouble(row[3], System.Globalization.CultureInfo.InvariantCulture)
                : 120.0;
            _cache.Add(new SampleCatalogEntry(
                SiqlValue.Str(row[0]),
                SiqlValue.Str(row[1]),
                SiqlValue.Str(row[2]),
                bpm,
                SiqlValue.Str(row[4]),
                SiqlValue.Str(row[5]),
                SiqlValue.Str(row[6])));
        }
    }

    public void Dispose() => _db.Dispose();
}
