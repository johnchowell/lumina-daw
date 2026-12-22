using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LuminaDaw.Core.Factories;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Controllers;

namespace LuminaDaw.Desktop.Factories;

/// <summary>
/// Factory building slim, reusable glassmorphic studio panels (Inspector, SiQL Browser, Export Suite, Git Versioning, Drivers).
/// </summary>
public static class PanelFactory
{
    public static Border CreateGlassBox(Control child, Thickness? padding = null) => new()
    {
        Classes = { "glass-panel" },
        Padding = padding ?? new Thickness(12),
        Child = child
    };

    public static TextBlock CreateSectionHeader(string title) => new()
    {
        Text = title.ToUpperInvariant(),
        FontSize = 11,
        FontWeight = FontWeight.SemiBold,
        LetterSpacing = 1.4,
        Foreground = Brush.Parse("#38BDF8"),
        Margin = new Thickness(0, 0, 0, 8)
    };

    /// <summary>Builds the Left SiQL Sample & Preset Library Browser panel.</summary>
    public static Control CreateSampleBrowserPanel(StudioUiController ui)
    {
        var listPanel = new StackPanel { Spacing = 6 };
        var searchBox = new TextBox { Watermark = "Search SiQL samples & presets...", Classes = { "studio-input" } };
        var catBox = new ComboBox
        {
            ItemsSource = new[] { "All", "Drums", "Bass", "Synths", "FX", "Imported" },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        void RefreshList()
        {
            ui.LibraryCtrl.SearchQuery = searchBox.Text ?? string.Empty;
            ui.LibraryCtrl.ActiveCategory = catBox.SelectedItem?.ToString() ?? "All";
            listPanel.Children.Clear();
            foreach (var entry in ui.LibraryCtrl.QuerySamples())
            {
                var btn = new Button
                {
                    Classes = { "sample-item" },
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Content = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = entry.Name, FontWeight = FontWeight.SemiBold, FontSize = 12, Foreground = Brush.Parse("#F1F5F9") },
                            new TextBlock { Text = $"{entry.Category} | {entry.Bpm:F0} BPM | {entry.MusicalKey}", FontSize = 10, Foreground = Brush.Parse("#94A3B8") }
                        }
                    }
                };
                btn.Click += (_, _) =>
                {
                    ui.MidiCtrl.TriggerPreviewNote(entry.Category == "Drums" ? 36 : 60, true, 110);
                    ui.SetStatus($"Auditioning SiQL asset: {entry.Name} ({entry.Bpm:F0} BPM)");
                };
                listPanel.Children.Add(btn);
            }
        }

        searchBox.TextChanged += (_, _) => RefreshList();
        catBox.SelectionChanged += (_, _) => RefreshList();
        RefreshList();

        var addAudioBtn = new Button { Content = "+ Audio Track", Classes = { "accent-btn" }, HorizontalAlignment = HorizontalAlignment.Stretch };
        addAudioBtn.Click += (_, _) => ui.ProjectCtrl.AddAudioTrack();

        var addMidiBtn = new Button { Content = "+ MIDI Synth Track", Classes = { "ghost-btn" }, HorizontalAlignment = HorizontalAlignment.Stretch };
        addMidiBtn.Click += (_, _) => ui.ProjectCtrl.AddMidiTrack();

        var root = new DockPanel { LastChildFill = true };
        var top = new StackPanel { Spacing = 8 };
        top.Children.Add(CreateSectionHeader("SiQL Sample Library"));
        top.Children.Add(searchBox);
        top.Children.Add(catBox);
        DockPanel.SetDock(top, Dock.Top);

        var bottom = new StackPanel { Spacing = 6, Margin = new Thickness(0, 10, 0, 0) };
        bottom.Children.Add(addAudioBtn);
        bottom.Children.Add(addMidiBtn);
        DockPanel.SetDock(bottom, Dock.Bottom);

        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = listPanel, Margin = new Thickness(0, 8, 0, 0) });

        return CreateGlassBox(root);
    }

    /// <summary>Builds the Right Inspector with Universal Plugin Wrapper controls (Dry/Wet, Delta Solo, Auto-Gain, Oversampling, A/B Morph) and Modulators.</summary>
    public static Control CreateInspectorPanel(StudioUiController ui)
    {
        var body = new StackPanel { Spacing = 10 };

        void Rebuild()
        {
            body.Children.Clear();
            var track = ui.ProjectCtrl.SelectedTrack ?? ui.Project.MasterBus;
            var fx = ui.ProjectCtrl.SelectedEffect ?? track.Effects.FirstOrDefault();

            body.Children.Add(CreateSectionHeader($"Track: {track.Name}"));

            // FX Rack Chain buttons
            var fxList = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var node in track.Effects)
            {
                bool active = fx?.Id == node.Id;
                var chip = new Button
                {
                    Content = node.IsBypassed ? $"{node.Name} (OFF)" : node.Name,
                    Classes = { active ? "accent-btn" : "ghost-btn" },
                    Margin = new Thickness(0, 0, 6, 6),
                    Padding = new Thickness(8, 4)
                };
                chip.Click += (_, _) => ui.ProjectCtrl.SelectEffect(node);
                fxList.Children.Add(chip);
            }
            body.Children.Add(fxList);

            // Insert new FX selector
            var addFxCombo = new ComboBox
            {
                ItemsSource = EffectFactory.AvailableEffects,
                PlaceholderText = "+ Insert Built-In FX...",
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            addFxCombo.SelectionChanged += (_, _) =>
            {
                if (addFxCombo.SelectedItem is string fxName)
                {
                    ui.ProjectCtrl.AddEffectToSelectedTrack(fxName);
                    ui.SetStatus($"Inserted {fxName} on {track.Name}");
                }
            };
            body.Children.Add(addFxCombo);

            if (fx is not null)
            {
                body.Children.Add(new Separator { Background = Brush.Parse("#1E293B"), Margin = new Thickness(0, 4) });
                body.Children.Add(CreateSectionHeader($"Universal Wrapper: {fx.Name}"));

                var dryWetLabel = new TextBlock { Text = $"Dry / Wet Mix: {fx.DryWet * 100:F0}%", FontSize = 11, Foreground = Brush.Parse("#CBD5E1") };
                var dryWetSlider = new Slider { Minimum = 0, Maximum = 1, Value = fx.DryWet };
                dryWetSlider.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Slider.ValueProperty)
                    {
                        fx.DryWet = dryWetSlider.Value;
                        dryWetLabel.Text = $"Dry / Wet Mix: {fx.DryWet * 100:F0}%";
                    }
                };
                body.Children.Add(dryWetLabel);
                body.Children.Add(dryWetSlider);

                var deltaCheck = new CheckBox { Content = "Delta / Null Solo (Hear Difference)", IsChecked = fx.DeltaSolo };
                deltaCheck.IsCheckedChanged += (_, _) => { fx.DeltaSolo = deltaCheck.IsChecked == true; ui.SetStatus($"{fx.Name} Delta Solo: {fx.DeltaSolo}"); };

                var autoGainCheck = new CheckBox { Content = "Loudness-Matched Auto-Gain", IsChecked = fx.AutoGainMatch };
                autoGainCheck.IsCheckedChanged += (_, _) => { fx.AutoGainMatch = autoGainCheck.IsChecked == true; ui.SetStatus($"{fx.Name} Auto-Gain: {fx.AutoGainMatch}"); };

                var bypassCheck = new CheckBox { Content = "Bypass Effect", IsChecked = fx.IsBypassed };
                bypassCheck.IsCheckedChanged += (_, _) => { fx.IsBypassed = bypassCheck.IsChecked == true; ui.SetStatus($"{fx.Name} Bypass: {fx.IsBypassed}"); };

                body.Children.Add(deltaCheck);
                body.Children.Add(autoGainCheck);
                body.Children.Add(bypassCheck);

                var osBox = new ComboBox
                {
                    ItemsSource = new[] { "Oversampling: 1x (Native)", "Oversampling: 2x", "Oversampling: 4x", "Oversampling: 8x" },
                    SelectedIndex = fx.OversamplingFactor switch { 2 => 1, 4 => 2, 8 => 3, _ => 0 },
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                osBox.SelectionChanged += (_, _) =>
                {
                    fx.OversamplingFactor = osBox.SelectedIndex switch { 1 => 2, 2 => 4, 3 => 8, _ => 1 };
                    ui.SetStatus($"{fx.Name} Oversampling: {fx.OversamplingFactor}x");
                };
                body.Children.Add(osBox);

                var chModeBox = new ComboBox
                {
                    ItemsSource = Enum.GetNames<EffectChannelMode>(),
                    SelectedItem = fx.ChannelMode.ToString(),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                chModeBox.SelectionChanged += (_, _) =>
                {
                    if (chModeBox.SelectedItem is string s && Enum.TryParse<EffectChannelMode>(s, out var m))
                        fx.ChannelMode = m;
                };
                body.Children.Add(chModeBox);

                // A/B Preset Morph
                var abRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                var saveA = new Button { Content = "Save A", Classes = { "ghost-btn" } };
                saveA.Click += (_, _) => { fx.SaveSlot(true); ui.SetStatus($"{fx.Name} saved Slot A"); };
                var saveB = new Button { Content = "Save B", Classes = { "ghost-btn" } };
                saveB.Click += (_, _) => { fx.SaveSlot(false); ui.SetStatus($"{fx.Name} saved Slot B"); };
                abRow.Children.Add(saveA);
                abRow.Children.Add(saveB);
                body.Children.Add(abRow);

                var morphSlider = new Slider { Minimum = 0, Maximum = 1, Value = 0 };
                morphSlider.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Slider.ValueProperty) fx.MorphAB(morphSlider.Value);
                };
                body.Children.Add(new TextBlock { Text = "A <-> B Morph", FontSize = 10.5, Foreground = Brush.Parse("#94A3B8") });
                body.Children.Add(morphSlider);

                // Unified Modulator Section
                body.Children.Add(new Separator { Background = Brush.Parse("#1E293B"), Margin = new Thickness(0, 4) });
                body.Children.Add(CreateSectionHeader($"Modulators ({track.Modulators.Count})"));
                foreach (var mod in track.Modulators)
                {
                    body.Children.Add(new TextBlock
                    {
                        Text = $"* {mod.Name} -> {mod.TargetParameter} ({mod.RateHz:F1} Hz)",
                        FontSize = 11,
                        Foreground = Brush.Parse("#2DD4BF")
                    });
                }
                var addLfo = new Button { Content = "+ Attach LFO Modulator", Classes = { "ghost-btn" }, HorizontalAlignment = HorizontalAlignment.Stretch };
                addLfo.Click += (_, _) => ui.ProjectCtrl.AddModulatorToSelectedEffect("LFO");
                body.Children.Add(addLfo);
            }
        }

        ui.ProjectCtrl.StateChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);
        Rebuild();

        return CreateGlassBox(new ScrollViewer { Content = body });
    }

    /// <summary>Builds the High-Quality Mastering & Multi-Format Export Suite panel.</summary>
    public static Control CreateMasteringExportPanel(StudioUiController ui)
    {
        var srBox = new ComboBox { ItemsSource = new[] { 44100, 48000, 88200, 96000, 192000 }, SelectedItem = 48000 };
        var bitBox = new ComboBox { ItemsSource = Enum.GetValues<ExportBitDepth>(), SelectedItem = ExportBitDepth.Int24 };
        var ditherBox = new ComboBox { ItemsSource = Enum.GetValues<DitherMode>(), SelectedItem = DitherMode.ShibataNoiseShaped };
        var srcBox = new ComboBox { ItemsSource = Enum.GetValues<ResampleQuality>(), SelectedItem = ResampleQuality.PolyphaseSincUltra };

        var normLufsCheck = new CheckBox { Content = "Normalize Integrated Loudness (BS.1770-4 / EBU R128)", IsChecked = true };
        var targetLufsBox = new TextBox { Text = "-14.0", Width = 80 };
        var ceilingBox = new TextBox { Text = "-1.0", Width = 80 };
        var wrapLoopCheck = new CheckBox { Content = "Wrap Remainder (Seamless Loop Tail Wrapping)", IsChecked = false };
        var autoTailCheck = new CheckBox { Content = "Auto-Tail Detection (-84 dBFS decay floor)", IsChecked = true };
        var ddpCheck = new CheckBox { Content = "Write DDP / CD-Text CUE Sheet with ISRC", IsChecked = true };
        var multiFmtCheck = new CheckBox { Content = "Simultaneous Single-Pass Render (WAV + FLAC + MP3 320k)", IsChecked = true };
        var isrcBox = new TextBox { Text = "US-LUM-26-00001", Width = 180 };

        var outputLog = new TextBlock
        {
            Text = "Ready for 64-bit offline mastering bounce.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#2DD4BF"),
            FontSize = 12
        };

        ExportOptionsObject BuildOptions() => new()
        {
            TargetSampleRate = (int)(srBox.SelectedItem ?? 48000),
            BitDepth = (ExportBitDepth)(bitBox.SelectedItem ?? ExportBitDepth.Int24),
            Dither = (DitherMode)(ditherBox.SelectedItem ?? DitherMode.ShibataNoiseShaped),
            ResampleMode = (ResampleQuality)(srcBox.SelectedItem ?? ResampleQuality.PolyphaseSincUltra),
            NormalizeLufs = normLufsCheck.IsChecked == true,
            TargetLufs = double.TryParse(targetLufsBox.Text, out double l) ? l : -14.0,
            TruePeakCeilingDb = double.TryParse(ceilingBox.Text, out double c) ? c : -1.0,
            WrapRemainderLoop = wrapLoopCheck.IsChecked == true,
            AutoTailDetect = autoTailCheck.IsChecked == true,
            WriteDdpCueSheet = ddpCheck.IsChecked == true,
            IsrcCode = isrcBox.Text ?? "US-LUM-26-00001",
            Title = ui.Project.Name,
            SimultaneousFormats = multiFmtCheck.IsChecked == true ? ["wav", "flac", "mp3"] : ["wav"]
        };

        var bounceBtn = new Button { Content = "Render Master Mix (Multi-Format)", Classes = { "accent-btn" } };
        bounceBtn.Click += async (_, _) =>
        {
            outputLog.Text = "Rendering 64-bit DSP master with BS.1770-4 loudness & Sinc SRC...";
            var opts = BuildOptions();
            string outDir = Path.Combine(Environment.CurrentDirectory, "exports");
            string basePath = Path.Combine(outDir, $"LuminaMaster_{DateTime.Now:yyyyMMdd_HHmmss}");
            try
            {
                var rep = await Task.Run(() => ui.ExportCtrl.ExportMaster(basePath, opts, ui.Project.LoopStartBeat, ui.Project.LoopEndBeat));
                outputLog.Text = $"Rendered {rep.DurationSeconds:F2}s @ {rep.SampleRate} Hz | Integrated: {rep.Loudness.IntegratedLufs:F1} LUFS | True Peak: {rep.Loudness.TruePeakDbTp:F2} dBTP\nFiles:\n- "
                                 + string.Join("\n- ", rep.OutputFiles);
                ui.SetStatus($"Master export complete ({rep.OutputFiles.Count} files)");
            }
            catch (Exception ex)
            {
                outputLog.Text = $"Export error: {ex.Message}";
            }
        };

        var stemBtn = new Button { Content = "Export Master-Bus-Aware Stems", Classes = { "ghost-btn" } };
        stemBtn.Click += async (_, _) =>
        {
            outputLog.Text = "Rendering isolated track stems through Master Bus...";
            var opts = BuildOptions();
            string outDir = Path.Combine(Environment.CurrentDirectory, "exports", $"Stems_{DateTime.Now:HHmmss}");
            var files = await Task.Run(() => ui.ExportCtrl.ExportStems(outDir, opts, ui.Project.LoopStartBeat, ui.Project.LoopEndBeat));
            outputLog.Text = $"Exported {files.Count} stems to {outDir}";
            ui.SetStatus($"Exported {files.Count} stems");
        };

        var dawProjBtn = new Button { Content = "Export Open .dawproject Archive", Classes = { "ghost-btn" } };
        dawProjBtn.Click += (_, _) =>
        {
            string p = Path.Combine(Environment.CurrentDirectory, "exports", "AuroraMidnight.dawproject");
            ui.ProjectCtrl.ExportDawProject(p);
            outputLog.Text = $"Wrote cross-DAW interchange archive: {p}";
            ui.SetStatus("Exported .dawproject");
        };

        var stack = new StackPanel { Spacing = 10, MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        stack.Children.Add(CreateSectionHeader("Audiophile Mastering & Multi-Format Export Suite"));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("180,220,180,220"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        AddLabeled(grid, 0, 0, "Sample Rate (Hz)", srBox);
        AddLabeled(grid, 0, 2, "Bit Depth", bitBox);
        AddLabeled(grid, 1, 0, "Dither & Shaping", ditherBox);
        AddLabeled(grid, 1, 2, "Sinc SRC Quality", srcBox);
        AddLabeled(grid, 2, 0, "Target LUFS", targetLufsBox);
        AddLabeled(grid, 2, 2, "True Peak Ceiling (dB)", ceilingBox);
        stack.Children.Add(grid);

        stack.Children.Add(normLufsCheck);
        stack.Children.Add(wrapLoopCheck);
        stack.Children.Add(autoTailCheck);
        stack.Children.Add(multiFmtCheck);
        stack.Children.Add(ddpCheck);

        var isrcRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        isrcRow.Children.Add(new TextBlock { Text = "ISRC Code:", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#94A3B8") });
        isrcRow.Children.Add(isrcBox);
        stack.Children.Add(isrcRow);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6, 0, 6) };
        actions.Children.Add(bounceBtn);
        actions.Children.Add(stemBtn);
        actions.Children.Add(dawProjBtn);
        stack.Children.Add(actions);
        stack.Children.Add(outputLog);

        return CreateGlassBox(new ScrollViewer { Content = stack }, new Thickness(18));
    }

    /// <summary>Builds the Git-Style Project Version Control, Diff, and Persistent Branching Undo Panel.</summary>
    public static Control CreateVersionControlPanel(StudioUiController ui)
    {
        var commitMsg = new TextBox { Watermark = "Commit message (e.g. 'Tighter drum bus glue')...", Width = 340 };
        var branchInput = new TextBox { Watermark = "New branch name...", Width = 180 };
        var diffOutput = new TextBlock { Text = "Select a commit to inspect mix diff or roll back a single track.", Foreground = Brush.Parse("#CBD5E1"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var commitsPanel = new StackPanel { Spacing = 6 };

        void RefreshCommits()
        {
            commitsPanel.Children.Clear();
            foreach (var c in ui.Project.Commits.AsEnumerable().Reverse())
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                row.Children.Add(new TextBlock
                {
                    Text = $"[{c.BranchName}] {c.Id[..6]} - {c.Message} ({c.CreatedUtc:HH:mm:ss}Z)",
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = Brush.Parse("#F1F5F9"),
                    FontSize = 12
                });

                var diffBtn = new Button { Content = "Diff", Classes = { "ghost-btn" }, Padding = new Thickness(8, 3) };
                diffBtn.Click += (_, _) =>
                {
                    var lines = ui.ProjectCtrl.DiffWorkingAgainstCommit(c.Id);
                    diffOutput.Text = $"Diff from {c.Id[..6]} -> Working Mix:\n" + string.Join("\n", lines);
                };

                var rollbackBtn = new Button { Content = "Rollback Selected Track", Classes = { "ghost-btn" }, Padding = new Thickness(8, 3) };
                rollbackBtn.Click += (_, _) =>
                {
                    if (ui.ProjectCtrl.SelectedTrack is { } tr)
                    {
                        ui.ProjectCtrl.RollbackSingleTrackToCommit(c.Id, tr.Id);
                        diffOutput.Text = $"Rolled back '{tr.Name}' to snapshot {c.Id[..6]} while preserving all other tracks.";
                    }
                };

                row.Children.Add(diffBtn);
                row.Children.Add(rollbackBtn);
                commitsPanel.Children.Add(row);
            }
        }

        var commitBtn = new Button { Content = "Commit Snapshot", Classes = { "accent-btn" } };
        commitBtn.Click += (_, _) =>
        {
            ui.ProjectCtrl.Commit(string.IsNullOrWhiteSpace(commitMsg.Text) ? "Mix checkpoint" : commitMsg.Text);
            commitMsg.Text = string.Empty;
            RefreshCommits();
        };

        var branchBtn = new Button { Content = "Create Branch", Classes = { "ghost-btn" } };
        branchBtn.Click += (_, _) =>
        {
            ui.ProjectCtrl.CreateBranch(branchInput.Text ?? string.Empty);
            branchInput.Text = string.Empty;
            RefreshCommits();
        };

        var undoBtn = new Button { Content = "Undo Last Action", Classes = { "ghost-btn" } };
        undoBtn.Click += (_, _) =>
        {
            bool ok = ui.ProjectCtrl.Undo();
            diffOutput.Text = ok ? "Reverted to parent node in persistent undo tree." : "Already at root undo node.";
        };

        ui.ProjectCtrl.StateChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(RefreshCommits);
        RefreshCommits();

        var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        topRow.Children.Add(commitMsg);
        topRow.Children.Add(commitBtn);
        topRow.Children.Add(branchInput);
        topRow.Children.Add(branchBtn);
        topRow.Children.Add(undoBtn);

        var root = new StackPanel { Spacing = 12 };
        root.Children.Add(CreateSectionHeader($"Git-Style Project Versioning (Active Branch: {ui.Project.ActiveBranch})"));
        root.Children.Add(topRow);
        root.Children.Add(CreateGlassBox(commitsPanel, new Thickness(10)));
        root.Children.Add(CreateGlassBox(diffOutput, new Thickness(10)));

        return CreateGlassBox(new ScrollViewer { Content = root }, new Thickness(18));
    }

    /// <summary>Builds the Cross-Platform Audio & MIDI Driver HAL Configuration Panel.</summary>
    public static Control CreateDriverSettingsPanel(StudioUiController ui)
    {
        var status = new TextBlock
        {
            Text = $"Active Backend: {ui.Engine.ActiveDriver.Name} | Sample Rate: {ui.Engine.ActiveDriver.SampleRate} Hz | Buffer: {ui.Engine.ActiveDriver.BufferSize} smp | Round-Trip: {ui.Engine.ActiveDriver.RoundTripLatencyMs:F2} ms | XRuns: {ui.Engine.ActiveDriver.XRunCount}",
            Foreground = Brush.Parse("#22D3EE"),
            FontSize = 12.5
        };

        var srBox = new ComboBox { ItemsSource = new[] { 44100, 48000, 88200, 96000, 192000 }, SelectedItem = ui.Engine.ActiveDriver.SampleRate };
        var bufBox = new ComboBox { ItemsSource = new[] { 32, 64, 128, 256, 512, 1024 }, SelectedItem = ui.Engine.ActiveDriver.BufferSize };

        var driverList = new StackPanel { Spacing = 6 };
        foreach (var drv in ui.Engine.AvailableDrivers)
        {
            bool avail = drv.ProbeAvailability();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            var badge = new Border
            {
                Background = avail ? Brush.Parse("#065F46") : Brush.Parse("#1E293B"),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 2),
                Child = new TextBlock { Text = avail ? "DETECTED" : drv.PlatformName.ToUpperInvariant(), FontSize = 10, Foreground = Brush.Parse("#E2E8F0") }
            };
            var switchBtn = new Button
            {
                Content = $"Activate {drv.Name}",
                IsEnabled = avail,
                Classes = { ui.Engine.ActiveDriver.DriverKind == drv.DriverKind ? "accent-btn" : "ghost-btn" }
            };
            switchBtn.Click += (_, _) =>
            {
                int sr = (int)(srBox.SelectedItem ?? 48000);
                int buf = (int)(bufBox.SelectedItem ?? 256);
                ui.Engine.SwitchDriver(drv.DriverKind, sr, buf);
                status.Text = $"Active Backend: {ui.Engine.ActiveDriver.Name} | {sr} Hz | {buf} smp | Latency: {ui.Engine.ActiveDriver.RoundTripLatencyMs:F2} ms";
                ui.SetStatus($"Switched audio driver to {ui.Engine.ActiveDriver.Name}");
            };
            row.Children.Add(badge);
            row.Children.Add(switchBtn);
            driverList.Children.Add(row);
        }

        var midiInfo = new TextBlock
        {
            Text = $"MIDI Engine: {ui.MidiCtrl.MidiDriver.BackendName} | MIDI 2.0 UMP: Enabled | MPE: Enabled | QWERTY Keys: Z-M & Q-P",
            Foreground = Brush.Parse("#C084FC"),
            FontSize = 12
        };

        var controlsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        controlsRow.Children.Add(new TextBlock { Text = "Sample Rate:", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#94A3B8") });
        controlsRow.Children.Add(srBox);
        controlsRow.Children.Add(new TextBlock { Text = "Buffer Size:", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#94A3B8") });
        controlsRow.Children.Add(bufBox);

        var root = new StackPanel { Spacing = 12 };
        root.Children.Add(CreateSectionHeader("Cross-Platform Audio & MIDI Hardware Abstraction Layer (Windows / macOS / Linux)"));
        root.Children.Add(status);
        root.Children.Add(controlsRow);
        root.Children.Add(driverList);
        root.Children.Add(new Separator { Background = Brush.Parse("#1E293B") });
        root.Children.Add(midiInfo);

        return CreateGlassBox(new ScrollViewer { Content = root }, new Thickness(18));
    }

    private static void AddLabeled(Grid grid, int row, int col, string label, Control ctrl)
    {
        var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#94A3B8"), FontSize = 11.5, Margin = new Thickness(0, 4, 10, 4) };
        ctrl.Margin = new Thickness(0, 4, 14, 4);
        Grid.SetRow(lbl, row); Grid.SetColumn(lbl, col);
        Grid.SetRow(ctrl, row); Grid.SetColumn(ctrl, col + 1);
        grid.Children.Add(lbl);
        grid.Children.Add(ctrl);
    }
}
