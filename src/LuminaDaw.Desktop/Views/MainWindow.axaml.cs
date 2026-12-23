using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Factories;
using LuminaDaw.Desktop.Views.Controls;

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
    private readonly ContentControl _workspaceContent;
    private readonly Dictionary<string, ModularPanelControl> _modules = new();
    private readonly StudioSelectorControl _layoutSelector;
    private readonly Popup _saveLayoutPopup;
    private readonly Popup _panelsPopup;
    private readonly TextBox _saveLayoutInput;
    private readonly DispatcherTimer _frameTimer;
    private readonly HashSet<int> _heldQwertyPitches = new();
    private bool _suppressLayoutSelector;
    private bool _draggingBpm;
    private double _bpmDragStartY;
    private double _bpmDragStartVal;
    private string _appliedFontProfile = string.Empty;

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
        _workspaceContent = new ContentControl { Content = _timeline };

        BackdropHost.Content = _backdrop;

        // Build modular movable & resizable studio subsections with top-right drag grips
        RegisterModule("browser", "SIQL SAMPLE RACK", "#00B4FF", PanelFactory.CreateSampleBrowserPanel(_ui));
        RegisterModule("workspace", "TIMELINE WORKSPACE", "#00B4FF", _workspaceContent);
        RegisterModule("inspector", "TRACK INSPECTOR", "#FF2E97", PanelFactory.CreateInspectorPanel(_ui));
        RegisterModule("analyzer", "SPECTRUM & LOUDNESS", "#FFD60A", _analyzer);

        // Build Layout Selector + Save Custom Layout Popup in header
        _layoutSelector = new StudioSelectorControl(_ui.Theme, _ui.LayoutCtrl.GetLayoutNames(), 0, "Layout");
        _layoutSelector.SelectionChanged += (name, _) =>
        {
            if (_suppressLayoutSelector) return;
            if (_ui.LayoutCtrl.SwitchLayout(name))
            {
                if (Enum.TryParse<StudioTabKind>(_ui.LayoutCtrl.ActiveLayout.PreferredTab, out var tab))
                    _ui.SwitchTab(tab);
                if (name.Equals("Mastering Lab", StringComparison.OrdinalIgnoreCase))
                    _ui.ProjectCtrl.SelectTrack(_ui.Project.MasterBus);
                _ui.SetStatus($"Switched layout: {name}");
                ApplyLayoutToCanvas();
            }
        };
        LayoutSelectorHost.Content = _layoutSelector;

        // Build Panels Visibility toggle popup so hidden subsections can always be restored
        var panelsMenu = new StackPanel { Spacing = 2 };
        _panelsPopup = new Popup
        {
            PlacementTarget = PanelsBtn,
            Placement = PlacementMode.BottomEdgeAlignedRight,
            IsLightDismissEnabled = true,
            Child = new Border
            {
                Classes = { "glass-panel" },
                BorderBrush = Brush.Parse("#CC00B4FF"),
                Padding = new Thickness(6),
                Width = 190,
                Child = panelsMenu
            }
        };
        PanelsBtn.Click += (_, _) =>
        {
            panelsMenu.Children.Clear();
            foreach (var mod in _ui.LayoutCtrl.ActiveLayout.Modules)
            {
                bool visible = mod.Width > 0.01 && mod.Height > 0.01;
                var tog = new StudioLedToggleControl(_ui.Theme, mod.Name, visible, _ui.Theme.AccentBlue);
                string mid = mod.ModuleId;
                tog.CheckedChanged += _ =>
                {
                    _ui.LayoutCtrl.ToggleModuleVisibility(mid);
                    ApplyLayoutToCanvas();
                };
                panelsMenu.Children.Add(tog);
            }
            _panelsPopup.IsOpen = !_panelsPopup.IsOpen;
        };
        ModularCanvas.Children.Add(_panelsPopup);

        // Interactive BPM drag & scroll
        BpmBorder.PointerPressed += (_, e) =>
        {
            _draggingBpm = true;
            _bpmDragStartY = e.GetPosition(BpmBorder).Y;
            _bpmDragStartVal = _ui.Project.Bpm;
            e.Pointer.Capture(BpmBorder);
        };
        BpmBorder.PointerMoved += (_, e) =>
        {
            if (!_draggingBpm) return;
            double dy = _bpmDragStartY - e.GetPosition(BpmBorder).Y;
            _ui.Transport.SetBpm(Math.Round(_bpmDragStartVal + dy * 0.5, 1));
        };
        BpmBorder.PointerReleased += (_, e) =>
        {
            if (!_draggingBpm) return;
            _draggingBpm = false;
            e.Pointer.Capture(null);
        };
        BpmBorder.PointerWheelChanged += (_, e) => _ui.Transport.SetBpm(Math.Round(_ui.Project.Bpm + (e.Delta.Y > 0 ? 1.0 : -1.0), 1));

        _saveLayoutInput = new TextBox { Watermark = "LAYOUT NAME...", Classes = { "studio-input" }, Width = 170 };
        var confirmSaveBtn = new Button { Content = "SAVE TO SIQL", Classes = { "accent-btn" } };
        var savePopStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        savePopStack.Children.Add(_saveLayoutInput);
        savePopStack.Children.Add(confirmSaveBtn);

        _saveLayoutPopup = new Popup
        {
            PlacementTarget = SaveLayoutBtn,
            Placement = PlacementMode.BottomEdgeAlignedRight,
            IsLightDismissEnabled = true,
            Child = new Border
            {
                Classes = { "glass-panel" },
                BorderBrush = Brush.Parse("#CC00B4FF"),
                Padding = new Thickness(6),
                Child = savePopStack
            }
        };
        confirmSaveBtn.Click += (_, _) => CommitSaveLayout();
        _saveLayoutInput.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitSaveLayout(); };
        ModularCanvas.Children.Add(_saveLayoutPopup);

        ModularCanvas.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty) ApplyLayoutToCanvas();
        };

        WireButtons();
        _ui.StateChanged += () => Dispatcher.UIThread.Post(() =>
        {
            RefreshHeaderControls();
            ApplyLayoutToCanvas();
        });
        RefreshHeaderControls();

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

        Deactivated += (_, _) => ReleaseAllQwertyNotes();
        Opened += OnWindowOpened;
        Closed += (_, _) =>
        {
            _frameTimer.Stop();
            _ui.Dispose();
        };
    }

    private void RegisterModule(string id, string title, string accentHex, Control body)
    {
        var panel = new ModularPanelControl(id, title, accentHex, _ui.Theme, body);
        panel.Activated += modId =>
        {
            _ui.LayoutCtrl.BringToFront(modId);
            ApplyLayoutToCanvas();
        };
        panel.BoundsDragged += (modId, pxRect) =>
        {
            double cw = Math.Max(1.0, ModularCanvas.Bounds.Width);
            double ch = Math.Max(1.0, ModularCanvas.Bounds.Height);
            _ui.LayoutCtrl.UpdateModuleBounds(modId, pxRect.X / cw, pxRect.Y / ch, pxRect.Width / cw, pxRect.Height / ch);
            ApplyLayoutToCanvas();
        };
        _modules[id] = panel;
        ModularCanvas.Children.Add(panel);
    }

    private void ApplyLayoutToCanvas()
    {
        double cw = ModularCanvas.Bounds.Width;
        double ch = ModularCanvas.Bounds.Height;
        if (cw < 40 || ch < 40) return;

        const double gap = 4.0;
        foreach (var (id, ctrl) in _modules)
        {
            var mod = _ui.LayoutCtrl.GetModule(id);
            if (mod is null || mod.Width <= 0.01 || mod.Height <= 0.01)
            {
                ctrl.IsVisible = false;
                continue;
            }

            ctrl.IsVisible = true;
            double x = Math.Round(mod.X * cw);
            double y = Math.Round(mod.Y * ch);
            double w = Math.Round(mod.Width * cw);
            double h = Math.Round(mod.Height * ch);

            // Clean hairline inset gutter between docked edges + preserve un-gapped LogicalBounds
            double rightInset = (mod.X + mod.Width < 0.995) ? gap : 0.0;
            double bottomInset = (mod.Y + mod.Height < 0.995) ? gap : 0.0;

            ctrl.LogicalBounds = new Rect(x, y, w, h);
            Canvas.SetLeft(ctrl, x);
            Canvas.SetTop(ctrl, y);
            ctrl.Width = Math.Max(120, w - rightInset);
            ctrl.Height = Math.Max(84, h - bottomInset);
            ctrl.ZIndex = mod.ZIndex;
        }
    }

    private void CommitSaveLayout()
    {
        string name = _saveLayoutInput.Text?.Trim() ?? string.Empty;
        var saved = _ui.LayoutCtrl.SaveCurrentLayout(name, _ui.ActiveTab.ToString());
        _saveLayoutInput.Text = string.Empty;
        _saveLayoutPopup.IsOpen = false;

        var names = _ui.LayoutCtrl.GetLayoutNames();
        int idx = names.ToList().FindIndex(n => n.Equals(saved.Name, StringComparison.OrdinalIgnoreCase));
        _suppressLayoutSelector = true;
        _layoutSelector.SetItems(names, idx);
        _suppressLayoutSelector = false;
        _ui.SetStatus($"Saved custom layout '{saved.Name}' to SiQL");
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

        SaveLayoutBtn.Click += (_, _) =>
        {
            _saveLayoutInput.Text = string.Empty;
            _saveLayoutPopup.IsOpen = !_saveLayoutPopup.IsOpen;
            if (_saveLayoutPopup.IsOpen) _saveLayoutInput.Focus();
        };
        ResetLayoutBtn.Click += (_, _) =>
        {
            _ui.LayoutCtrl.ResetActiveLayout();
            _ui.SetStatus($"Reset layout '{_ui.LayoutCtrl.ActiveLayout.Name}'");
            ApplyLayoutToCanvas();
        };

        MonoBtn.Click += (_, _) => _ui.Engine.ToggleControlRoomMono();
        DimBtn.Click += (_, _) => _ui.Engine.ToggleControlRoomDim();
        RefBtn.Click += (_, _) => _ui.Engine.ToggleReferenceSolo();
        FontBtn.Click += (_, _) => _ui.CycleFontProfile();
        FxTierBtn.Click += (_, _) => _ui.CycleEffectsTier();
    }

    private void RefreshHeaderControls()
    {
        PlayBtn.Content = _ui.Transport.IsPlaying ? "PAUSE" : "PLAY";
        PlayBtn.Classes.Set("accent-btn", _ui.Transport.IsPlaying);
        PlayBtn.Classes.Set("ghost-btn", !_ui.Transport.IsPlaying);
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
        FontBtn.Content = _ui.Theme.FontProfileName.ToUpperInvariant();
        if (_appliedFontProfile != _ui.Theme.FontProfileName)
        {
            _appliedFontProfile = _ui.Theme.FontProfileName;
            FontFamily = new FontFamily(_ui.Theme.UiAvaloniaFontUri);
            FontWeight = FontWeight.Normal;
            TimecodeText.FontFamily = new FontFamily(_ui.Theme.MonoAvaloniaFontUri);
            BpmText.FontFamily = new FontFamily(_ui.Theme.MonoAvaloniaFontUri);
            InvalidateGpuChildren(this);
        }

        FxTierBtn.Content = _ui.Theme.EffectsTier switch
        {
            Objects.VisualEffectsTier.Ultra => "FX: HI",
            Objects.VisualEffectsTier.Balanced => "FX: MD",
            _ => "FX: LO"
        };

        BpmText.Text = $"{_ui.Project.Bpm:F1} BPM";
        StatusText.Text = _ui.StatusBanner;
        EngineBadge.Text = $"{_ui.Engine.ActiveDriver.Name} | {_ui.Project.SampleRate / 1000.0:F1} kHz | {_ui.Engine.ActiveDriver.RoundTripLatencyMs:F1} ms | XRuns: {_ui.Engine.ActiveDriver.XRunCount} | 64-bit Float";

        SetTabStyle(TabTimelineBtn, StudioTabKind.Timeline);
        SetTabStyle(TabPianoBtn, StudioTabKind.PianoRoll);
        SetTabStyle(TabMixerBtn, StudioTabKind.Mixer);
        SetTabStyle(TabExportBtn, StudioTabKind.MasteringExport);
        SetTabStyle(TabGitBtn, StudioTabKind.VersionControl);
        SetTabStyle(TabDriverBtn, StudioTabKind.Drivers);

        (_workspaceContent.Content, string wsTitle) = _ui.ActiveTab switch
        {
            StudioTabKind.PianoRoll => ((Control)_pianoRoll, "PIANO ROLL WORKSPACE"),
            StudioTabKind.Mixer => ((Control)_mixer, "MIXER CONSOLE"),
            StudioTabKind.MasteringExport => (_exportPanel, "MASTERING & EXPORT SUITE"),
            StudioTabKind.VersionControl => (_versionPanel, "GIT-STYLE VERSIONING"),
            StudioTabKind.Drivers => (_driverPanel, "AUDIO & MIDI DRIVERS"),
            _ => ((Control)_timeline, "TIMELINE WORKSPACE")
        };
        if (_modules.TryGetValue("workspace", out var wsMod))
            wsMod.Title = wsTitle;
    }

    private static void InvalidateGpuChildren(Visual root)
    {
        if (root is GpuCanvasBase gpu) gpu.InvalidateVisual();
        foreach (var child in Avalonia.VisualTree.VisualExtensions.GetVisualChildren(root))
            InvalidateGpuChildren(child);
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
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) return;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.Key == Key.Z)
            {
                bool ok = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? _ui.ProjectCtrl.Redo() : _ui.ProjectCtrl.Undo();
                _ui.SetStatus(ok ? "Undo/Redo applied" : "At history boundary");
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Y)
            {
                bool ok = _ui.ProjectCtrl.Redo();
                _ui.SetStatus(ok ? "Redo applied" : "At latest undo node");
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Space) { _ui.Transport.TogglePlay(); e.Handled = true; }
        else if (e.Key == Key.Home) { _ui.Transport.Stop(); e.Handled = true; }
        else if (e.Key == Key.L) { _ui.Transport.ToggleLoop(); e.Handled = true; }
        else if (e.Key == Key.R) { _ui.Transport.ToggleRecord(); e.Handled = true; }
        else if (e.Key == Key.OemOpenBrackets) { _ui.MidiCtrl.OctaveOffset = Math.Clamp(_ui.MidiCtrl.OctaveOffset - 1, 1, 7); _ui.SetStatus($"QWERTY Octave: C{_ui.MidiCtrl.OctaveOffset}"); e.Handled = true; }
        else if (e.Key == Key.OemCloseBrackets) { _ui.MidiCtrl.OctaveOffset = Math.Clamp(_ui.MidiCtrl.OctaveOffset + 1, 1, 7); _ui.SetStatus($"QWERTY Octave: C{_ui.MidiCtrl.OctaveOffset}"); e.Handled = true; }
        else if (QwertyPitches.TryGetValue(e.Key, out int basePitch))
        {
            int pitch = Math.Clamp(basePitch + (_ui.MidiCtrl.OctaveOffset - 4) * 12, 0, 127);
            if (_heldQwertyPitches.Add(pitch))
                _ui.MidiCtrl.TriggerPreviewNote(pitch, true, 108);
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (QwertyPitches.TryGetValue(e.Key, out int basePitch))
        {
            int pitch = Math.Clamp(basePitch + (_ui.MidiCtrl.OctaveOffset - 4) * 12, 0, 127);
            if (_heldQwertyPitches.Remove(pitch))
                _ui.MidiCtrl.TriggerPreviewNote(pitch, false);
        }
    }

    private void ReleaseAllQwertyNotes()
    {
        foreach (int pitch in _heldQwertyPitches)
            _ui.MidiCtrl.TriggerPreviewNote(pitch, false);
        _heldQwertyPitches.Clear();
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        ApplyLayoutToCanvas();
        if (string.IsNullOrWhiteSpace(Program.ScreenshotOutputPath)) return;

        _ui.Transport.Play();
        await Task.Delay(500);

        string outPath = Program.ScreenshotOutputPath;
        string dir = Path.GetDirectoryName(Path.GetFullPath(outPath))!;
        Directory.CreateDirectory(dir);
        var pixelSize = new PixelSize((int)Math.Max(1, Bounds.Width), (int)Math.Max(1, Bounds.Height));

        // 1. Default Studio Layout with Lato + JetBrains Mono
        _ui.SetFontProfile("Lato");
        RefreshHeaderControls();
        await Task.Delay(120);
        SaveWindowPng(outPath, pixelSize);

        // 2. Piano Roll View (Default Studio Layout)
        if (_ui.Project.Tracks.Count >= 3) _ui.ProjectCtrl.SelectTrack(_ui.Project.Tracks[2]);
        _ui.SwitchTab(StudioTabKind.PianoRoll);
        await Task.Delay(180);
        SaveWindowPng(Path.Combine(dir, "lumina_pianoroll.png"), pixelSize);

        // 3. Wide Arrangement Layout
        _ui.SwitchTab(StudioTabKind.Timeline);
        _ui.LayoutCtrl.SwitchLayout("Wide Arrangement");
        SyncLayoutSelector("Wide Arrangement");
        ApplyLayoutToCanvas();
        await Task.Delay(180);
        SaveWindowPng(Path.Combine(dir, "lumina_layout_wide.png"), pixelSize);

        // 4. Mixing Console Layout
        _ui.LayoutCtrl.SwitchLayout("Mixing Console");
        SyncLayoutSelector("Mixing Console");
        _ui.SwitchTab(StudioTabKind.Mixer);
        ApplyLayoutToCanvas();
        await Task.Delay(180);
        SaveWindowPng(Path.Combine(dir, "lumina_mixer.png"), pixelSize);

        // 5. Mastering Lab Layout (auto-selects Master Bus in Inspector!)
        _ui.LayoutCtrl.SwitchLayout("Mastering Lab");
        SyncLayoutSelector("Mastering Lab");
        _ui.ProjectCtrl.SelectTrack(_ui.Project.MasterBus);
        _ui.SwitchTab(StudioTabKind.MasteringExport);
        ApplyLayoutToCanvas();
        await Task.Delay(180);
        SaveWindowPng(Path.Combine(dir, "lumina_export.png"), pixelSize);

        Close();
    }

    private void SyncLayoutSelector(string name)
    {
        var names = _ui.LayoutCtrl.GetLayoutNames();
        int idx = names.ToList().FindIndex(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        _suppressLayoutSelector = true;
        _layoutSelector.SetItems(names, idx);
        _suppressLayoutSelector = false;
    }

    private void SaveWindowPng(string path, PixelSize size)
    {
        using var rtb = new RenderTargetBitmap(size, new Vector(96, 96));
        rtb.Render(this);
        rtb.Save(path);
    }
}
