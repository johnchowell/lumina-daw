using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Factories;

namespace LuminaDaw.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly StudioUiController _ui;
    private readonly AmbientBackdropCanvas _backdrop;
    private readonly TimelineCanvas _timeline;
    private readonly PianoRollCanvas _pianoRoll;
    private readonly MixerCanvas _mixer;
    private readonly AnalyzerCanvas _analyzer;
    private readonly Control _exportPanel;
    private readonly Control _versionPanel;
    private readonly Control _driverPanel;
    private readonly DispatcherTimer _frameTimer;

    private static readonly Dictionary<Key, int> QwertyPitches = new()
    {
        [Key.Z] = 60, [Key.S] = 61, [Key.X] = 62, [Key.D] = 63,
        [Key.C] = 64, [Key.V] = 65, [Key.G] = 66, [Key.B] = 67,
        [Key.H] = 68, [Key.N] = 69, [Key.J] = 70, [Key.M] = 71,
        [Key.OemComma] = 72
    };

    public MainWindow()
    {
        InitializeComponent();

        _ui = new StudioUiController();
        _backdrop = new AmbientBackdropCanvas(_ui);
        _timeline = new TimelineCanvas(_ui);
        _pianoRoll = new PianoRollCanvas(_ui);
        _mixer = new MixerCanvas(_ui);
        _analyzer = new AnalyzerCanvas(_ui);
        _exportPanel = PanelFactory.CreateMasteringExportPanel(_ui);
        _versionPanel = PanelFactory.CreateVersionControlPanel(_ui);
        _driverPanel = PanelFactory.CreateDriverSettingsPanel(_ui);

        BackdropHost.Content = _backdrop;
        LeftBrowserHost.Content = PanelFactory.CreateSampleBrowserPanel(_ui);
        RightInspectorHost.Content = PanelFactory.CreateInspectorPanel(_ui);
        BottomAnalyzerHost.Content = _analyzer;
        CenterWorkspaceHost.Content = _timeline;

        WireButtons();
        _ui.StateChanged += () => Dispatcher.UIThread.Post(RefreshHeaderControls);
        RefreshHeaderControls();

        // 60 FPS GPU animation & telemetry refresh loop
        _frameTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _frameTimer.Tick += (_, _) =>
        {
            _backdrop.InvalidateVisual();
            _analyzer.InvalidateVisual();
            if (_ui.ActiveTab == StudioTabKind.Timeline) _timeline.InvalidateVisual();
            else if (_ui.ActiveTab == StudioTabKind.PianoRoll) _pianoRoll.InvalidateVisual();
            else if (_ui.ActiveTab == StudioTabKind.Mixer) _mixer.InvalidateVisual();

            TimecodeText.Text = _ui.Transport.FormatTimecode();
        };
        _frameTimer.Start();

        Opened += OnWindowOpened;
        Closed += (_, _) =>
        {
            _frameTimer.Stop();
            _ui.Dispose();
        };
    }

    private void WireButtons()
    {
        PlayBtn.Click += (_, _) => _ui.Transport.TogglePlay();
        StopBtn.Click += (_, _) => _ui.Transport.Stop();
        RecBtn.Click += (_, _) => _ui.Transport.ToggleRecord();
        LoopBtn.Click += (_, _) => _ui.Transport.ToggleLoop();
        ClickBtn.Click += (_, _) => { _ui.Transport.MetronomeEnabled = !_ui.Transport.MetronomeEnabled; RefreshHeaderControls(); };

        TabTimelineBtn.Click += (_, _) => _ui.SwitchTab(StudioTabKind.Timeline);
        TabPianoBtn.Click += (_, _) => _ui.SwitchTab(StudioTabKind.PianoRoll);
        TabMixerBtn.Click += (_, _) => _ui.SwitchTab(StudioTabKind.Mixer);
        TabExportBtn.Click += (_, _) => _ui.SwitchTab(StudioTabKind.MasteringExport);
        TabGitBtn.Click += (_, _) => _ui.SwitchTab(StudioTabKind.VersionControl);
        TabDriverBtn.Click += (_, _) => _ui.SwitchTab(StudioTabKind.Drivers);

        MonoBtn.Click += (_, _) => _ui.Engine.ToggleControlRoomMono();
        DimBtn.Click += (_, _) => _ui.Engine.ToggleControlRoomDim();
        RefBtn.Click += (_, _) => _ui.Engine.ToggleReferenceSolo();
        FxTierBtn.Click += (_, _) => _ui.CycleEffectsTier();
    }

    private void RefreshHeaderControls()
    {
        PlayBtn.Content = _ui.Transport.IsPlaying ? "PAUSE" : "PLAY";
        RecBtn.Classes.Set("pink-btn", _ui.Transport.IsRecording);
        RecBtn.Classes.Set("ghost-btn", !_ui.Transport.IsRecording);
        LoopBtn.Classes.Set("yellow-btn", _ui.Project.IsLoopEnabled);
        LoopBtn.Classes.Set("ghost-btn", !_ui.Project.IsLoopEnabled);
        ClickBtn.Classes.Set("accent-btn", _ui.Transport.MetronomeEnabled);
        ClickBtn.Classes.Set("ghost-btn", !_ui.Transport.MetronomeEnabled);
        MonoBtn.Classes.Set("yellow-btn", _ui.Project.MasterBus.MonoCheck);
        MonoBtn.Classes.Set("ghost-btn", !_ui.Project.MasterBus.MonoCheck);
        DimBtn.Classes.Set("pink-btn", _ui.Project.MasterBus.DimActive);
        DimBtn.Classes.Set("ghost-btn", !_ui.Project.MasterBus.DimActive);
        RefBtn.Classes.Set("accent-btn", _ui.Project.MasterBus.ReferenceSolo);
        RefBtn.Classes.Set("ghost-btn", !_ui.Project.MasterBus.ReferenceSolo);
        FxTierBtn.Content = _ui.Theme.EffectsTier switch
        {
            Objects.VisualEffectsTier.Ultra => "FX: HI",
            Objects.VisualEffectsTier.Balanced => "FX: MD",
            _ => "FX: LO"
        };

        BpmText.Text = $"{_ui.Project.Bpm:F1} BPM";
        StatusText.Text = _ui.StatusBanner;
        EngineBadge.Text = $"{_ui.Engine.ActiveDriver.Name} | {_ui.Project.SampleRate / 1000.0:F1} kHz | 64-bit Float | GPU Skia";

        SetTabStyle(TabTimelineBtn, StudioTabKind.Timeline);
        SetTabStyle(TabPianoBtn, StudioTabKind.PianoRoll);
        SetTabStyle(TabMixerBtn, StudioTabKind.Mixer);
        SetTabStyle(TabExportBtn, StudioTabKind.MasteringExport);
        SetTabStyle(TabGitBtn, StudioTabKind.VersionControl);
        SetTabStyle(TabDriverBtn, StudioTabKind.Drivers);

        CenterWorkspaceHost.Content = _ui.ActiveTab switch
        {
            StudioTabKind.PianoRoll => _pianoRoll,
            StudioTabKind.Mixer => _mixer,
            StudioTabKind.MasteringExport => _exportPanel,
            StudioTabKind.VersionControl => _versionPanel,
            StudioTabKind.Drivers => _driverPanel,
            _ => _timeline
        };
    }

    private void SetTabStyle(Button btn, StudioTabKind kind)
    {
        bool active = _ui.ActiveTab == kind;
        btn.Classes.Set("accent-btn", active);
        btn.Classes.Set("ghost-btn", !active);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Space && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox)
        {
            _ui.Transport.TogglePlay();
            e.Handled = true;
        }
        else if (e.Key == Key.Home)
        {
            _ui.Transport.Stop();
            e.Handled = true;
        }
        else if (QwertyPitches.TryGetValue(e.Key, out int pitch) && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox)
        {
            _ui.MidiCtrl.TriggerPreviewNote(pitch, true, 108);
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (QwertyPitches.TryGetValue(e.Key, out int pitch))
            _ui.MidiCtrl.TriggerPreviewNote(pitch, false);
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Program.ScreenshotOutputPath)) return;

        // Start playback briefly so live waveforms, FFT spectrum, goniometer, and meters animate vibrantly
        _ui.Transport.Play();
        await Task.Delay(500);

        string outPath = Program.ScreenshotOutputPath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);

        var pixelSize = new PixelSize((int)Math.Max(1, Bounds.Width), (int)Math.Max(1, Bounds.Height));
        using var rtb = new RenderTargetBitmap(pixelSize, new Vector(96, 96));
        rtb.Render(this);
        rtb.Save(outPath);

        // Also capture Mixer and Piano Roll views if requested folder
        string dir = Path.GetDirectoryName(Path.GetFullPath(outPath))!;
        _ui.SwitchTab(StudioTabKind.Mixer);
        await Task.Delay(180);
        using (var rtbMix = new RenderTargetBitmap(pixelSize, new Vector(96, 96)))
        {
            rtbMix.Render(this);
            rtbMix.Save(Path.Combine(dir, "lumina_mixer.png"));
        }

        if (_ui.Project.Tracks.Count >= 3) _ui.ProjectCtrl.SelectTrack(_ui.Project.Tracks[2]); // Prism Lead with MPE curves
        _ui.SwitchTab(StudioTabKind.PianoRoll);
        await Task.Delay(180);
        using (var rtbPiano = new RenderTargetBitmap(pixelSize, new Vector(96, 96)))
        {
            rtbPiano.Render(this);
            rtbPiano.Save(Path.Combine(dir, "lumina_pianoroll.png"));
        }

        _ui.SwitchTab(StudioTabKind.MasteringExport);
        await Task.Delay(180);
        using (var rtbExp = new RenderTargetBitmap(pixelSize, new Vector(96, 96)))
        {
            rtbExp.Render(this);
            rtbExp.Save(Path.Combine(dir, "lumina_export.png"));
        }

        Close();
    }
}
