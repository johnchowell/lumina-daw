using System.Text.Json;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Objects;
using Web.Library.Siql;

namespace LuminaDaw.Desktop.Helpers;

/// <summary>
/// Persists named user studio layouts in SiQL (via Web.Library.Siql) and supplies built-in pro presets.
/// </summary>
public sealed class LayoutStorageHelper : IDisposable
{
    private readonly SiqlDatabase _db;

    public LayoutStorageHelper(string databaseFolder)
    {
        _db = new SiqlDatabase(databaseFolder, new SiqlDatabaseOptions { OwnerOnly = true, ExclusiveLock = true });
        EnsureSchema();
    }

    private void EnsureSchema()
    {
        var tables = _db.Execute("SHOW TABLES");
        bool exists = tables.Rows.Any(r => r.Count > 0 && string.Equals(SiqlValue.Str(r[0]), "studio_layouts", StringComparison.OrdinalIgnoreCase));
        if (!exists)
            _db.Execute("CREATE TABLE studio_layouts (name TEXT, preferred_tab TEXT, payload_json TEXT)");
    }

    public List<StudioLayoutObject> LoadAllLayouts()
    {
        var result = CreateBuiltInPresets();
        var rows = _db.Select("SELECT name, preferred_tab, payload_json FROM studio_layouts");
        foreach (var row in rows)
        {
            if (row.Count < 3) continue;
            string name = SiqlValue.Str(row[0]);
            string tab = SiqlValue.Str(row[1]);
            string json = SiqlValue.Str(row[2]);
            try
            {
                var mods = JsonSerializer.Deserialize<List<StudioModuleObject>>(json, DomainObject.SharedJsonOptions);
                if (mods is null || mods.Count == 0) continue;
                int existingIdx = result.FindIndex(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                var loaded = new StudioLayoutObject { Name = name, PreferredTab = tab, IsBuiltIn = false, Modules = mods };
                if (existingIdx >= 0) result[existingIdx] = loaded;
                else result.Add(loaded);
            }
            catch { }
        }
        return result;
    }

    public void SaveLayout(StudioLayoutObject layout)
    {
        string json = JsonSerializer.Serialize(layout.Modules, DomainObject.SharedJsonOptions);
        _db.Execute($"DELETE FROM studio_layouts WHERE name = {SiqlValue.Of(layout.Name)}");
        _db.Execute($"INSERT INTO studio_layouts (name, preferred_tab, payload_json) VALUES ({SiqlValue.Of(layout.Name)}, {SiqlValue.Of(layout.PreferredTab)}, {SiqlValue.Of(json)})");
    }

    public void DeleteLayout(string name) =>
        _db.Execute($"DELETE FROM studio_layouts WHERE name = {SiqlValue.Of(name)}");

    public static List<StudioLayoutObject> CreateBuiltInPresets() =>
    [
        new StudioLayoutObject
        {
            Name = "Default Studio",
            IsBuiltIn = true,
            PreferredTab = "Timeline",
            Modules =
            [
                new StudioModuleObject { ModuleId = "browser", Name = "SIQL SAMPLE RACK", ColorHex = "#00B4FF", X = 0.0, Y = 0.0, Width = 0.145, Height = 0.855, ZIndex = 1 },
                new StudioModuleObject { ModuleId = "workspace", Name = "WORKSPACE", ColorHex = "#00B4FF", X = 0.145, Y = 0.0, Width = 0.675, Height = 0.855, ZIndex = 2 },
                new StudioModuleObject { ModuleId = "inspector", Name = "TRACK INSPECTOR", ColorHex = "#FF2E97", X = 0.820, Y = 0.0, Width = 0.180, Height = 0.855, ZIndex = 3 },
                new StudioModuleObject { ModuleId = "analyzer", Name = "SPECTRUM & LOUDNESS", ColorHex = "#FFD60A", X = 0.0, Y = 0.855, Width = 1.0, Height = 0.145, ZIndex = 4 }
            ]
        },
        new StudioLayoutObject
        {
            Name = "Wide Arrangement",
            IsBuiltIn = true,
            PreferredTab = "Timeline",
            Modules =
            [
                new StudioModuleObject { ModuleId = "workspace", Name = "WORKSPACE", ColorHex = "#00B4FF", X = 0.0, Y = 0.0, Width = 0.780, Height = 0.840, ZIndex = 2 },
                new StudioModuleObject { ModuleId = "inspector", Name = "TRACK INSPECTOR", ColorHex = "#FF2E97", X = 0.780, Y = 0.0, Width = 0.220, Height = 0.540, ZIndex = 3 },
                new StudioModuleObject { ModuleId = "browser", Name = "SIQL SAMPLE RACK", ColorHex = "#00B4FF", X = 0.780, Y = 0.540, Width = 0.220, Height = 0.460, ZIndex = 1 },
                new StudioModuleObject { ModuleId = "analyzer", Name = "SPECTRUM & LOUDNESS", ColorHex = "#FFD60A", X = 0.0, Y = 0.840, Width = 0.780, Height = 0.160, ZIndex = 4 }
            ]
        },
        new StudioLayoutObject
        {
            Name = "Mixing Console",
            IsBuiltIn = true,
            PreferredTab = "Mixer",
            Modules =
            [
                new StudioModuleObject { ModuleId = "workspace", Name = "WORKSPACE", ColorHex = "#00B4FF", X = 0.0, Y = 0.0, Width = 0.800, Height = 0.760, ZIndex = 2 },
                new StudioModuleObject { ModuleId = "inspector", Name = "TRACK INSPECTOR", ColorHex = "#FF2E97", X = 0.800, Y = 0.0, Width = 0.200, Height = 1.0, ZIndex = 3 },
                new StudioModuleObject { ModuleId = "analyzer", Name = "SPECTRUM & LOUDNESS", ColorHex = "#FFD60A", X = 0.0, Y = 0.760, Width = 0.800, Height = 0.240, ZIndex = 4 },
                new StudioModuleObject { ModuleId = "browser", Name = "SIQL SAMPLE RACK", ColorHex = "#00B4FF", X = 0.0, Y = 0.0, Width = 0.0, Height = 0.0, ZIndex = 0 }
            ]
        },
        new StudioLayoutObject
        {
            Name = "Mastering Lab",
            IsBuiltIn = true,
            PreferredTab = "MasteringExport",
            Modules =
            [
                new StudioModuleObject { ModuleId = "inspector", Name = "TRACK INSPECTOR", ColorHex = "#FF2E97", X = 0.0, Y = 0.0, Width = 0.210, Height = 1.0, ZIndex = 3 },
                new StudioModuleObject { ModuleId = "workspace", Name = "WORKSPACE", ColorHex = "#00B4FF", X = 0.210, Y = 0.0, Width = 0.790, Height = 0.700, ZIndex = 2 },
                new StudioModuleObject { ModuleId = "analyzer", Name = "SPECTRUM & LOUDNESS", ColorHex = "#FFD60A", X = 0.210, Y = 0.700, Width = 0.790, Height = 0.300, ZIndex = 4 },
                new StudioModuleObject { ModuleId = "browser", Name = "SIQL SAMPLE RACK", ColorHex = "#00B4FF", X = 0.0, Y = 0.0, Width = 0.0, Height = 0.0, ZIndex = 0 }
            ]
        }
    ];

    public void Dispose() => _db.Dispose();
}
