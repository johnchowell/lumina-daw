using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LuminaDaw.Core.Factories;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Views.Controls;

namespace LuminaDaw.Desktop.Factories;

/// <summary>
/// Factory building sharp hardware-styled studio panels using custom GPU controls (zero stock checkboxes/dropdowns/sliders).
/// </summary>
public static class PanelFactory
{
    public static Border CreateGlassBox(Control child, Thickness? padding = null) => new()
    {
        Classes = { "glass-panel" },
        Padding = padding ?? new Thickness(8),
        Child = child
    };

    public static StackPanel CreateSectionHeader(string title, string accentHex = "#00B4FF")
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(0, 0, 0, 4) };
        row.Children.Add(new Border { Width = 1, Height = 10, Background = Brush.Parse(accentHex), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock
        {
            Text = title.ToUpperInvariant(),
            FontSize = 10.5,
            FontWeight = FontWeight.Normal,
            LetterSpacing = 1.7,
            Foreground = Brush.Parse("#CBD5E1"),
            VerticalAlignment = VerticalAlignment.Center
        });
        return row;
    }

    /// <summary>Builds the Left SiQL Sample & Preset Library Browser panel.</summary>
    public static Control CreateSampleBrowserPanel(StudioUiController ui)
    {
        var listPanel = new StackPanel { Spacing = 3 };
        var searchBox = new TextBox { Watermark = "FILTER SIQL ASSETS...", Classes = { "studio-input" } };
        var catSelector = new StudioSelectorControl(
            ui.Theme,
            ["All", "Drums", "Bass", "Synths", "FX", "Imported"],
            initialIndex: 0,
            prefixLabel: "Category");

        void RefreshList()
        {
            ui.LibraryCtrl.SearchQuery = searchBox.Text ?? string.Empty;
            ui.LibraryCtrl.ActiveCategory = catSelector.SelectedItem ?? "All";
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
                        Spacing = 2,
                        Children =
                        {
                            new TextBlock { Text = entry.Name, FontWeight = FontWeight.Normal, FontSize = 12, LetterSpacing = 0.75, Foreground = Brush.Parse("#F1F5F9") },
                            new TextBlock { Text = $"{entry.Category.ToUpperInvariant()}  |  {entry.Bpm:F0} BPM  |  {entry.MusicalKey}", FontWeight = FontWeight.Light, FontSize = 10, LetterSpacing = 0.8, Foreground = Brush.Parse("#8EA2C2") }
                        }
                    }
                };
                btn.Click += async (_, _) =>
                {
                    int pitch = entry.Category == "Drums" ? 36 : entry.Category == "Bass" ? 45 : 60;
                    ui.MidiCtrl.TriggerPreviewNote(pitch, true, 108);
                    ui.SetStatus($"Auditioning SiQL asset: {entry.Name} ({entry.Bpm:F0} BPM)");
                    await Task.Delay(260);
                    ui.MidiCtrl.TriggerPreviewNote(pitch, false);
                };
                listPanel.Children.Add(btn);
            }
        }

        searchBox.TextChanged += (_, _) => RefreshList();
        catSelector.SelectionChanged += (_, _) => RefreshList();
        RefreshList();

        var addAudioBtn = new Button { Content = "+ AUDIO TRACK", Classes = { "accent-btn" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        addAudioBtn.Click += (_, _) => ui.ProjectCtrl.AddAudioTrack();

        var addMidiBtn = new Button { Content = "+ MIDI SYNTH TRACK", Classes = { "ghost-btn" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        addMidiBtn.Click += (_, _) => ui.ProjectCtrl.AddMidiTrack();

        var root = new DockPanel { LastChildFill = true, Margin = new Thickness(7) };
        var top = new StackPanel { Spacing = 5 };
        top.Children.Add(searchBox);
        top.Children.Add(catSelector);
        DockPanel.SetDock(top, Dock.Top);

        var bottom = new StackPanel { Spacing = 4, Margin = new Thickness(0, 6, 0, 0) };
        bottom.Children.Add(addAudioBtn);
        bottom.Children.Add(addMidiBtn);
        DockPanel.SetDock(bottom, Dock.Bottom);

        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = listPanel, Margin = new Thickness(0, 5, 0, 0) });

        return root;
    }

    /// <summary>Builds the Right Inspector with custom hardware toggles, faders, and LCD rack selectors.</summary>
    public static Control CreateInspectorPanel(StudioUiController ui)
    {
        var body = new StackPanel { Spacing = 5 };

        void Rebuild()
        {
            body.Children.Clear();
            var track = ui.ProjectCtrl.SelectedTrack ?? ui.Project.MasterBus;
            var fx = ui.ProjectCtrl.SelectedEffect ?? track.Effects.FirstOrDefault();

            body.Children.Add(CreateSectionHeader($"Track: {track.Name}", "#FF2E97"));

            var fxList = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var node in track.Effects)
            {
                bool active = fx?.Id == node.Id;
                var chip = new Button
                {
                    Content = node.IsBypassed ? $"{node.Name} [BYP]" : node.Name.ToUpperInvariant(),
                    Classes = { active ? "yellow-btn" : "ghost-btn" },
                    Margin = new Thickness(0, 0, 4, 4),
                    Padding = new Thickness(7, 0),
                    FontSize = 10
                };
                chip.Click += (_, _) => ui.ProjectCtrl.SelectEffect(node);
                fxList.Children.Add(chip);
            }
            body.Children.Add(fxList);

            var insertSelector = new StudioSelectorControl(
                ui.Theme,
                EffectFactory.AvailableEffects,
                initialIndex: -1,
                placeholder: "+ INSERT DSP",
                showStepButtons: false);
            insertSelector.SelectionChanged += (fxName, _) =>
            {
                ui.ProjectCtrl.AddEffectToSelectedTrack(fxName);
                ui.SetStatus($"Inserted {fxName} on {track.Name}");
            };

            if (fx is not null)
            {
                var fxActionRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                Grid.SetColumn(insertSelector, 0);
                var removeFxBtn = new Button
                {
                    Content = "REMOVE",
                    Classes = { "pink-btn" },
                    Margin = new Thickness(4, 0, 0, 0),
                    Padding = new Thickness(7, 0),
                    FontSize = 9.5
                };
                removeFxBtn.Click += (_, _) => ui.ProjectCtrl.RemoveEffectFromSelectedTrack(fx);
                Grid.SetColumn(removeFxBtn, 1);
                fxActionRow.Children.Add(insertSelector);
                fxActionRow.Children.Add(removeFxBtn);
                body.Children.Add(fxActionRow);
            }
            else
            {
                body.Children.Add(insertSelector);
            }

            if (fx is not null)
            {
                // Real live DSP Parameters for the selected effect!
                if (fx.ParameterSpecs.Count > 0)
                {
                    body.Children.Add(new Border { Height = 1, Background = Brush.Parse("#2264748B"), Margin = new Thickness(0, 3) });
                    body.Children.Add(CreateSectionHeader($"{fx.Name} Parameters", "#00B4FF"));
                    foreach (var spec in fx.ParameterSpecs)
                    {
                        string unit = string.IsNullOrEmpty(spec.Unit) ? "" : " " + spec.Unit;
                        var paramSlider = new StudioHardwareSliderControl(
                            ui.Theme,
                            spec.DisplayName,
                            spec.Min,
                            spec.Max,
                            fx.GetBaseParam(spec.Key, spec.Default),
                            v => $"{v:F1}{unit}");
                        paramSlider.ValueChanged += v => fx.SetParam(spec.Key, v);
                        body.Children.Add(paramSlider);
                    }
                }

                body.Children.Add(new Border { Height = 1, Background = Brush.Parse("#2264748B"), Margin = new Thickness(0, 3) });
                body.Children.Add(CreateSectionHeader($"Wrapper: {fx.Name}", "#FFD60A"));

                var dryWetSlider = new StudioHardwareSliderControl(ui.Theme, "Dry / Wet Mix", 0.0, 1.0, fx.DryWet, v => $"{v * 100:F0}%");
                dryWetSlider.ValueChanged += v => fx.DryWet = v;
                body.Children.Add(dryWetSlider);

                var deltaToggle = new StudioLedToggleControl(ui.Theme, "DELTA / NULL SOLO", fx.DeltaSolo, ui.Theme.AccentYellow);
                deltaToggle.CheckedChanged += on => { fx.DeltaSolo = on; ui.SetStatus($"{fx.Name} Delta Solo: {on}"); };

                var autoGainToggle = new StudioLedToggleControl(ui.Theme, "AUTO-GAIN MATCH", fx.AutoGainMatch, ui.Theme.AccentBlue);
                autoGainToggle.CheckedChanged += on => { fx.AutoGainMatch = on; ui.SetStatus($"{fx.Name} Auto-Gain: {on}"); };

                var bypassToggle = new StudioLedToggleControl(ui.Theme, "BYPASS PROCESSOR", fx.IsBypassed, ui.Theme.AccentPink);
                bypassToggle.CheckedChanged += on => { fx.IsBypassed = on; ui.SetStatus($"{fx.Name} Bypass: {on}"); };

                body.Children.Add(deltaToggle);
                body.Children.Add(autoGainToggle);
                body.Children.Add(bypassToggle);

                var osSelector = new StudioSelectorControl(
                    ui.Theme,
                    ["1x Native", "2x Linear", "4x Precision", "8x Mastering"],
                    fx.OversamplingFactor switch { 2 => 1, 4 => 2, 8 => 3, _ => 0 },
                    prefixLabel: "Oversample");
                osSelector.SelectionChanged += (_, idx) =>
                {
                    fx.OversamplingFactor = idx switch { 1 => 2, 2 => 4, 3 => 8, _ => 1 };
                    ui.SetStatus($"{fx.Name} Oversampling: {fx.OversamplingFactor}x");
                };
                body.Children.Add(osSelector);

                var modeNames = Enum.GetNames<EffectChannelMode>();
                var chSelector = new StudioSelectorControl(
                    ui.Theme,
                    modeNames,
                    Array.IndexOf(modeNames, fx.ChannelMode.ToString()),
                    prefixLabel: "Routing");
                chSelector.SelectionChanged += (name, _) =>
                {
                    if (Enum.TryParse<EffectChannelMode>(name, out var m))
                        fx.ChannelMode = m;
                };
                body.Children.Add(chSelector);

                var abRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(0, 2, 0, 0) };
                var saveA = new Button { Content = "STORE A", Classes = { "ghost-btn" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) };
                saveA.Click += (_, _) => { fx.SaveSlot(true); ui.SetStatus($"{fx.Name} stored Slot A"); };
                var saveB = new Button { Content = "STORE B", Classes = { "ghost-btn" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) };
                saveB.Click += (_, _) => { fx.SaveSlot(false); ui.SetStatus($"{fx.Name} stored Slot B"); };
                Grid.SetColumn(saveA, 0); Grid.SetColumn(saveB, 1);
                abRow.Children.Add(saveA);
                abRow.Children.Add(saveB);
                body.Children.Add(abRow);

                var morphSlider = new StudioHardwareSliderControl(ui.Theme, "A / B State Morph", 0.0, 1.0, 0.0, v => $"A:{(1 - v) * 100:F0} / B:{v * 100:F0}");
                morphSlider.ValueChanged += v => fx.MorphAB(v);
                body.Children.Add(morphSlider);

                body.Children.Add(new Border { Height = 1, Background = Brush.Parse("#2264748B"), Margin = new Thickness(0, 3) });
                body.Children.Add(CreateSectionHeader($"Modulators ({track.Modulators.Count})", "#00B4FF"));
                foreach (var mod in track.Modulators)
                {
                    var modGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    var modTxt = new TextBlock
                    {
                        Text = $"{mod.Name.ToUpperInvariant()} -> {mod.TargetParameter} ({mod.RateHz:F1} Hz)",
                        FontSize = 10,
                        Foreground = Brush.Parse("#FFD60A"),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    var delMod = new Button { Content = "X", Classes = { "ghost-btn" }, Height = 20, Padding = new Thickness(5, 0), FontSize = 9 };
                    delMod.Click += (_, _) => ui.ProjectCtrl.RemoveModulatorFromSelectedTrack(mod);
                    Grid.SetColumn(modTxt, 0); Grid.SetColumn(delMod, 1);
                    modGrid.Children.Add(modTxt); modGrid.Children.Add(delMod);

                    body.Children.Add(new Border
                    {
                        Background = Brush.Parse("#AA080E20"),
                        BorderBrush = Brush.Parse("#4400B4FF"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(2),
                        Padding = new Thickness(7, 2),
                        Child = modGrid
                    });
                }
                var modSelector = new StudioSelectorControl(
                    ui.Theme,
                    ["LFO", "Env Follower", "Step Mod"],
                    initialIndex: -1,
                    placeholder: "+ ATTACH MODULATOR",
                    showStepButtons: false);
                modSelector.SelectionChanged += (kind, _) => ui.ProjectCtrl.AddModulatorToSelectedEffect(kind);
                body.Children.Add(modSelector);
            }
        }

        ui.ProjectCtrl.StateChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);
        Rebuild();

        return new ScrollViewer { Content = body, Padding = new Thickness(8) };
    }

    /// <summary>Builds the High-Quality Mastering & Multi-Format Export Suite with custom hardware controls.</summary>
    public static Control CreateMasteringExportPanel(StudioUiController ui)
    {
        int[] rates = [44100, 48000, 88200, 96000, 192000];
        var srSelector = new StudioSelectorControl(ui.Theme, rates.Select(r => $"{r / 1000.0:0.#} kHz"), 1, "Sample Rate");
        var bitValues = Enum.GetValues<ExportBitDepth>();
        string[] bitLabels = ["16-bit PCM", "24-bit PCM", "32-bit Float", "64-bit Float"];
        var bitSelector = new StudioSelectorControl(ui.Theme, bitLabels, 1, "Bit Depth");
        var ditherValues = Enum.GetValues<DitherMode>();
        string[] ditherLabels = ["None", "TPDF Dither", "POW-r Shaped", "Shibata Shaped"];
        var ditherSelector = new StudioSelectorControl(ui.Theme, ditherLabels, 3, "Dither");
        var srcValues = Enum.GetValues<ResampleQuality>();
        string[] srcLabels = ["Fast Linear", "Sinc Medium", "Sinc Ultra"];
        var srcSelector = new StudioSelectorControl(ui.Theme, srcLabels, 2, "Sinc SRC");

        var lufsSlider = new StudioHardwareSliderControl(ui.Theme, "Target Integrated Loudness", -24.0, -6.0, -14.0, v => $"{v:F1} LUFS");
        var ceilSlider = new StudioHardwareSliderControl(ui.Theme, "True Peak Limiter Ceiling", -6.0, -0.1, -1.0, v => $"{v:F2} dBTP");

        var normToggle = new StudioLedToggleControl(ui.Theme, "BS.1770-4 / EBU R128 LOUDNESS NORMALIZATION", true, ui.Theme.AccentBlue);
        var wrapToggle = new StudioLedToggleControl(ui.Theme, "WRAP REMAINDER (SEAMLESS LOOP TAIL)", false, ui.Theme.AccentYellow);
        var tailToggle = new StudioLedToggleControl(ui.Theme, "AUTO-TAIL DETECTION (-84 dBFS FLOOR)", true, ui.Theme.AccentBlue);
        var multiToggle = new StudioLedToggleControl(ui.Theme, "SINGLE-PASS MULTI-FORMAT (WAV + FLAC + MP3 320K)", true, ui.Theme.AccentPink);
        var ddpToggle = new StudioLedToggleControl(ui.Theme, "WRITE DDP / CD-TEXT CUE SHEET WITH ISRC", true, ui.Theme.AccentYellow);

        var isrcBox = new TextBox { Text = "US-LUM-26-00001", Width = 200, Classes = { "studio-input" } };

        var outputLog = new TextBlock
        {
            Text = "READY FOR 64-BIT OFFLINE MASTERING BOUNCE.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#00B4FF"),
            FontSize = 11.5
        };

        ExportOptionsObject BuildOptions() => new()
        {
            TargetSampleRate = rates[Math.Clamp(srSelector.SelectedIndex, 0, rates.Length - 1)],
            BitDepth = bitValues[Math.Clamp(bitSelector.SelectedIndex, 0, bitValues.Length - 1)],
            Dither = ditherValues[Math.Clamp(ditherSelector.SelectedIndex, 0, ditherValues.Length - 1)],
            ResampleMode = srcValues[Math.Clamp(srcSelector.SelectedIndex, 0, srcValues.Length - 1)],
            NormalizeLufs = normToggle.IsChecked,
            TargetLufs = lufsSlider.Value,
            TruePeakCeilingDb = ceilSlider.Value,
            WrapRemainderLoop = wrapToggle.IsChecked,
            AutoTailDetect = tailToggle.IsChecked,
            WriteDdpCueSheet = ddpToggle.IsChecked,
            IsrcCode = isrcBox.Text ?? "US-LUM-26-00001",
            Title = ui.Project.Name,
            SimultaneousFormats = multiToggle.IsChecked ? ["wav", "flac", "mp3"] : ["wav"]
        };

        var bounceBtn = new Button { Content = "RENDER MASTER MIX (MULTI-FORMAT)", Classes = { "accent-btn" } };
        var stemBtn = new Button { Content = "EXPORT MASTER-BUS STEMS", Classes = { "ghost-btn" } };

        bounceBtn.Click += async (_, _) =>
        {
            bounceBtn.IsEnabled = stemBtn.IsEnabled = false;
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
            catch (Exception ex) { outputLog.Text = $"Export error: {ex.Message}"; }
            finally { bounceBtn.IsEnabled = stemBtn.IsEnabled = true; }
        };

        stemBtn.Click += async (_, _) =>
        {
            bounceBtn.IsEnabled = stemBtn.IsEnabled = false;
            outputLog.Text = "Rendering isolated track stems through Master Bus...";
            var opts = BuildOptions();
            string outDir = Path.Combine(Environment.CurrentDirectory, "exports", $"Stems_{DateTime.Now:HHmmss}");
            try
            {
                var files = await Task.Run(() => ui.ExportCtrl.ExportStems(outDir, opts, ui.Project.LoopStartBeat, ui.Project.LoopEndBeat));
                outputLog.Text = $"Exported {files.Count} stems to {outDir}";
                ui.SetStatus($"Exported {files.Count} stems");
            }
            catch (Exception ex) { outputLog.Text = $"Stem export error: {ex.Message}"; }
            finally { bounceBtn.IsEnabled = stemBtn.IsEnabled = true; }
        };

        var dawProjBtn = new Button { Content = "EXPORT .DAWPROJECT", Classes = { "ghost-btn" } };
        dawProjBtn.Click += (_, _) =>
        {
            string p = Path.Combine(Environment.CurrentDirectory, "exports", "AuroraMidnight.dawproject");
            ui.ProjectCtrl.ExportDawProject(p);
            outputLog.Text = $"Wrote cross-DAW interchange archive: {p}";
            ui.SetStatus("Exported .dawproject");
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        PlaceCell(grid, 0, 0, srSelector);
        PlaceCell(grid, 0, 1, bitSelector);
        PlaceCell(grid, 1, 0, ditherSelector);
        PlaceCell(grid, 1, 1, srcSelector);
        PlaceCell(grid, 2, 0, lufsSlider);
        PlaceCell(grid, 2, 1, ceilSlider);

        var isrcRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        isrcRow.Children.Add(new TextBlock { Text = "ISRC CODE:", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#8EA2C2"), FontSize = 11 });
        isrcRow.Children.Add(isrcBox);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6) };
        actions.Children.Add(bounceBtn);
        actions.Children.Add(stemBtn);
        actions.Children.Add(dawProjBtn);

        var stack = new StackPanel { Spacing = 5, MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Stretch };
        stack.Children.Add(CreateSectionHeader("Audiophile Mastering & Multi-Format Export Suite", "#FFD60A"));
        stack.Children.Add(grid);
        stack.Children.Add(normToggle);
        stack.Children.Add(wrapToggle);
        stack.Children.Add(tailToggle);
        stack.Children.Add(multiToggle);
        stack.Children.Add(ddpToggle);
        stack.Children.Add(isrcRow);
        stack.Children.Add(actions);
        stack.Children.Add(CreateGlassBox(outputLog, new Thickness(8)));

        return CreateGlassBox(new ScrollViewer { Content = stack }, new Thickness(12));
    }

    /// <summary>Builds the Git-Style Project Version Control, Diff, and Persistent Branching Undo Panel.</summary>
    public static Control CreateVersionControlPanel(StudioUiController ui)
    {
        var commitMsg = new TextBox { Watermark = "COMMIT MESSAGE (E.G. 'TIGHTER DRUM BUS GLUE')", Width = 320, Classes = { "studio-input" } };
        var branchInput = new TextBox { Watermark = "NEW BRANCH...", Width = 160, Classes = { "studio-input" } };
        var diffOutput = new TextBlock { Text = "Select a commit to inspect mix diff or roll back a single track.", Foreground = Brush.Parse("#CBD5E1"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
        var commitsPanel = new StackPanel { Spacing = 6 };

        void RefreshCommits()
        {
            commitsPanel.Children.Clear();
            foreach (var c in ui.Project.Commits.AsEnumerable().Reverse())
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                row.Children.Add(new Border
                {
                    Background = Brush.Parse("#3300B4FF"),
                    BorderBrush = Brush.Parse("#00B4FF"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(6, 2),
                    Child = new TextBlock { Text = c.BranchName.ToUpperInvariant(), FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = Brush.Parse("#FFD60A") }
                });
                row.Children.Add(new TextBlock
                {
                    Text = $"{c.Id[..6]}  {c.Message}  ({c.CreatedUtc:HH:mm:ss}Z)",
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = Brush.Parse("#F1F5F9"),
                    FontSize = 11.5
                });

                var diffBtn = new Button { Content = "DIFF", Classes = { "ghost-btn" }, Padding = new Thickness(8, 3) };
                diffBtn.Click += (_, _) =>
                {
                    var lines = ui.ProjectCtrl.DiffWorkingAgainstCommit(c.Id);
                    diffOutput.Text = $"Diff from {c.Id[..6]} -> Working Mix:\n" + string.Join("\n", lines);
                };

                var rollbackBtn = new Button { Content = "ROLLBACK TRACK", Classes = { "ghost-btn" }, Padding = new Thickness(8, 3) };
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

        var commitBtn = new Button { Content = "COMMIT SNAPSHOT", Classes = { "accent-btn" } };
        commitBtn.Click += (_, _) =>
        {
            ui.ProjectCtrl.Commit(string.IsNullOrWhiteSpace(commitMsg.Text) ? "Mix checkpoint" : commitMsg.Text);
            commitMsg.Text = string.Empty;
            RefreshCommits();
        };

        var branchBtn = new Button { Content = "NEW BRANCH", Classes = { "ghost-btn" } };
        branchBtn.Click += (_, _) =>
        {
            ui.ProjectCtrl.CreateBranch(branchInput.Text ?? string.Empty);
            branchInput.Text = string.Empty;
            RefreshCommits();
        };

        var undoBtn = new Button { Content = "UNDO TREE STEP", Classes = { "yellow-btn" } };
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

        var root = new StackPanel { Spacing = 10 };
        root.Children.Add(CreateSectionHeader($"Git-Style Project Versioning (Branch: {ui.Project.ActiveBranch})", "#FF2E97"));
        root.Children.Add(topRow);
        root.Children.Add(CreateGlassBox(commitsPanel, new Thickness(10)));
        root.Children.Add(CreateGlassBox(diffOutput, new Thickness(10)));

        return CreateGlassBox(new ScrollViewer { Content = root }, new Thickness(16));
    }

    /// <summary>Builds the Cross-Platform Audio & MIDI Driver HAL Configuration Panel using custom selectors.</summary>
    public static Control CreateDriverSettingsPanel(StudioUiController ui)
    {
        var status = new TextBlock
        {
            Text = $"ACTIVE: {ui.Engine.ActiveDriver.Name.ToUpperInvariant()}  |  {ui.Engine.ActiveDriver.SampleRate} HZ  |  {ui.Engine.ActiveDriver.BufferSize} SMP  |  LATENCY: {ui.Engine.ActiveDriver.RoundTripLatencyMs:F2} MS  |  XRUNS: {ui.Engine.ActiveDriver.XRunCount}",
            Foreground = Brush.Parse("#FFD60A"),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold
        };

        int[] rates = [44100, 48000, 88200, 96000, 192000];
        int[] bufs = [32, 64, 128, 256, 512, 1024];
        var srSelector = new StudioSelectorControl(ui.Theme, rates.Select(r => $"{r} Hz"), Array.IndexOf(rates, ui.Engine.ActiveDriver.SampleRate) is >= 0 and var i ? i : 1, "Sample Rate") { Width = 210 };
        var bufSelector = new StudioSelectorControl(ui.Theme, bufs.Select(b => $"{b} samples"), Array.IndexOf(bufs, ui.Engine.ActiveDriver.BufferSize) is >= 0 and var j ? j : 3, "Buffer Size") { Width = 210 };

        var driverList = new StackPanel { Spacing = 6 };
        foreach (var drv in ui.Engine.AvailableDrivers)
        {
            bool avail = drv.ProbeAvailability();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var badge = new Border
            {
                Background = avail ? Brush.Parse("#3300B4FF") : Brush.Parse("#221E293B"),
                BorderBrush = avail ? Brush.Parse("#00B4FF") : Brush.Parse("#4464748B"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(7, 3),
                Width = 92,
                Child = new TextBlock { Text = avail ? "DETECTED" : drv.PlatformName.ToUpperInvariant(), FontSize = 9.5, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = avail ? Brush.Parse("#00B4FF") : Brush.Parse("#64748B") }
            };
            var switchBtn = new Button
            {
                Content = drv.Name.ToUpperInvariant(),
                IsEnabled = avail,
                Classes = { ui.Engine.ActiveDriver.DriverKind == drv.DriverKind ? "accent-btn" : "ghost-btn" }
            };
            switchBtn.Click += (_, _) =>
            {
                int sr = rates[Math.Clamp(srSelector.SelectedIndex, 0, rates.Length - 1)];
                int buf = bufs[Math.Clamp(bufSelector.SelectedIndex, 0, bufs.Length - 1)];
                ui.Engine.SwitchDriver(drv.DriverKind, sr, buf);
                status.Text = $"ACTIVE: {ui.Engine.ActiveDriver.Name.ToUpperInvariant()}  |  {sr} HZ  |  {buf} SMP  |  LATENCY: {ui.Engine.ActiveDriver.RoundTripLatencyMs:F2} MS";
                ui.SetStatus($"Switched audio driver to {ui.Engine.ActiveDriver.Name}");
            };
            row.Children.Add(badge);
            row.Children.Add(switchBtn);
            driverList.Children.Add(row);
        }

        var midiInfo = new TextBlock
        {
            Text = $"MIDI ENGINE: {ui.MidiCtrl.MidiDriver.BackendName.ToUpperInvariant()}  |  MIDI 2.0 UMP: ON  |  MPE: ON  |  QWERTY: Z-M",
            Foreground = Brush.Parse("#FF2E97"),
            FontSize = 11.5
        };

        var controlsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        controlsRow.Children.Add(srSelector);
        controlsRow.Children.Add(bufSelector);

        var root = new StackPanel { Spacing = 10 };
        root.Children.Add(CreateSectionHeader("Cross-Platform Audio & MIDI Hardware Abstraction Layer", "#00B4FF"));
        root.Children.Add(status);
        root.Children.Add(controlsRow);
        root.Children.Add(driverList);
        root.Children.Add(new Border { Height = 1, Background = Brush.Parse("#33FF2E97") });
        root.Children.Add(midiInfo);

        return CreateGlassBox(new ScrollViewer { Content = root }, new Thickness(16));
    }

    private static void PlaceCell(Grid grid, int row, int col, Control ctrl)
    {
        ctrl.Margin = new Thickness(0, 4, col == 0 ? 12 : 0, 4);
        Grid.SetRow(ctrl, row);
        Grid.SetColumn(ctrl, col);
        grid.Children.Add(ctrl);
    }
}
