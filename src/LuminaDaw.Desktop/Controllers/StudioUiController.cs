using LuminaDaw.Core.Controllers;
using LuminaDaw.Core.Factories;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Objects;

namespace LuminaDaw.Desktop.Controllers;

public enum StudioTabKind
{
    Timeline,
    PianoRoll,
    Mixer,
    MasteringExport,
    VersionControl,
    Drivers
}

/// <summary>
/// Central desktop UI coordinator binding Core audio, MIDI, project, export, and SiQL library controllers to GPU views.
/// </summary>
public sealed class StudioUiController : BaseController
{
    public ProjectObject Project { get; }
    public TransportController Transport { get; }
    public AudioEngineController Engine { get; }
    public ProjectController ProjectCtrl { get; }
    public ExportController ExportCtrl { get; }
    public MidiController MidiCtrl { get; }
    public LibraryController LibraryCtrl { get; }
    public LayoutController LayoutCtrl { get; }
    public ThemePaletteObject Theme { get; } = new();

    public StudioTabKind ActiveTab { get; private set; } = StudioTabKind.Timeline;
    public double TimelineZoomPixelsPerBeat { get; set; } = 56.0;
    public double TimelineScrollBeat { get; set; } = 0.0;
    public string StatusBanner { get; private set; } = "LuminaDAW ready — 64-bit DSP Engine & GPU Renderer Active";

    public StudioUiController(string? dataFolder = null)
    {
        string baseDir = dataFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LuminaDaw");
        string dbDir = Path.Combine(baseDir, "siql-library");
        string layoutDir = Path.Combine(baseDir, "siql-layouts");

        Project = TrackFactory.CreateStarterProject();
        Transport = new TransportController(Project);
        Engine = new AudioEngineController(Project, Transport);
        ProjectCtrl = new ProjectController(Project);
        ExportCtrl = new ExportController(Engine);
        MidiCtrl = new MidiController(ProjectCtrl, Transport);
        LibraryCtrl = new LibraryController(dbDir);
        LayoutCtrl = new LayoutController(layoutDir);

        Engine.StartEngine(Project.SampleRate, 256);
        StatusBanner = $"Audio Driver: {Engine.ActiveDriver.Name} | {Project.SampleRate / 1000.0:F1} kHz | 64-bit Float";

        Transport.StateChanged += RaiseStateChanged;
        Engine.StateChanged += RaiseStateChanged;
        ProjectCtrl.StateChanged += RaiseStateChanged;
        MidiCtrl.StateChanged += RaiseStateChanged;
        LibraryCtrl.StateChanged += RaiseStateChanged;
        LayoutCtrl.StateChanged += RaiseStateChanged;
    }

    public void SwitchTab(StudioTabKind tab)
    {
        ActiveTab = tab;
        RaiseStateChanged();
    }

    public void CycleEffectsTier()
    {
        Theme.EffectsTier = Theme.EffectsTier switch
        {
            VisualEffectsTier.Ultra => VisualEffectsTier.Balanced,
            VisualEffectsTier.Balanced => VisualEffectsTier.ReducedMotion,
            _ => VisualEffectsTier.Ultra
        };
        Theme.BloomIntensity = Theme.EffectsTier == VisualEffectsTier.Ultra ? 1.0f :
            Theme.EffectsTier == VisualEffectsTier.Balanced ? 0.45f : 0.0f;
        SetStatus($"Visual Effects Tier: {Theme.EffectsTier}");
    }

    public void CycleFontProfile()
    {
        string next = Theme.CycleFontProfile();
        SetStatus($"Typography: {next} ({Theme.UiFontFamily} / {Theme.MonoFontFamily})");
    }

    public void SetFontProfile(string profileName)
    {
        Theme.SetFontProfile(profileName);
        SetStatus($"Typography: {Theme.FontProfileName} ({Theme.UiFontFamily} / {Theme.MonoFontFamily})");
    }

    public void SetStatus(string message)
    {
        StatusBanner = message;
        RaiseStateChanged();
    }

    public override void Dispose()
    {
        Engine.Dispose();
        MidiCtrl.Dispose();
        LibraryCtrl.Dispose();
        LayoutCtrl.Dispose();
    }
}
