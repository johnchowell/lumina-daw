using LuminaDaw.Core.Helpers;

namespace LuminaDaw.Core.Controllers;

/// <summary>Manages the SiQL-backed sample and preset library catalog.</summary>
public sealed class LibraryController : BaseController
{
    private readonly SampleLibraryHelper _store;
    public string ActiveCategory { get; set; } = "All";
    public string SearchQuery { get; set; } = string.Empty;

    public LibraryController(string databaseFolder)
    {
        _store = new SampleLibraryHelper(databaseFolder);
    }

    public IReadOnlyList<SampleCatalogEntry> QuerySamples() =>
        _store.Search(SearchQuery, ActiveCategory);

    public void RegisterImportedFile(string filePath, double bpm, string category = "Imported")
    {
        var entry = new SampleCatalogEntry(
            $"smp_{Guid.NewGuid():N}"[..12],
            Path.GetFileNameWithoutExtension(filePath),
            category,
            bpm,
            "C",
            filePath,
            Path.GetExtension(filePath).TrimStart('.'));
        _store.AddEntry(entry);
        RaiseStateChanged();
    }

    public override void Dispose() => _store.Dispose();
}
