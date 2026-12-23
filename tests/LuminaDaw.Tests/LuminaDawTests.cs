using LuminaDaw.Core.Controllers;
using LuminaDaw.Core.Factories;
using LuminaDaw.Core.Helpers;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Controllers;
using Xunit;

namespace LuminaDaw.Tests;

public sealed class LuminaDawTests
{
    [Fact]
    public void StarterProject_And_Factories_Use_Clean_Inheritance()
    {
        var project = TrackFactory.CreateStarterProject();
        Assert.True(project.Tracks.Count >= 5);
        Assert.Contains(project.Tracks, t => t is AudioTrackObject);
        Assert.Contains(project.Tracks, t => t is MidiTrackObject);
        Assert.NotNull(project.ReferenceTrack);
        Assert.NotEmpty(project.Commits);
        Assert.NotEmpty(project.UndoTree);

        var drivers = AudioDriverFactory.CreateAllPlatformDrivers();
        Assert.Contains(drivers, d => d.DriverKind == AudioDriverKind.Asio);
        Assert.Contains(drivers, d => d.DriverKind == AudioDriverKind.CoreAudio);
        Assert.Contains(drivers, d => d.DriverKind == AudioDriverKind.PipeWire);
        Assert.Contains(drivers, d => d.DriverKind == AudioDriverKind.WasapiExclusive);
        Assert.Contains(drivers, d => d.DriverKind == AudioDriverKind.Jack);
        Assert.Contains(drivers, d => d.DriverKind == AudioDriverKind.Alsa);
    }

    [Fact]
    public void UniversalEffectWrapper_Supports_DeltaSolo_AutoGain_Oversampling_And_ABMorph()
    {
        var eq = new ParametricEqEffect();
        eq.SetParam("HighGainDb", 6.0);
        eq.SaveSlot(true);
        eq.SetParam("HighGainDb", -6.0);
        eq.SaveSlot(false);
        eq.MorphAB(0.5);
        Assert.InRange(eq.GetParam("HighGainDb"), -0.01, 0.01);

        var util = new UtilityEffect();
        util.SetParam("GainDb", 0.0);
        util.DeltaSolo = true;
        var l = Enumerable.Range(0, 256).Select(i => Math.Sin(i * 0.1)).ToArray();
        var r = l.ToArray();
        util.ProcessBlock(l, r, 256, 48000);
        Assert.True(l.Max(Math.Abs) < 1e-9, "Unity gain in Delta Solo must null to silence.");

        var sat = new TapeSaturationEffect { OversamplingFactor = 4, AutoGainMatch = true, DryWet = 0.75 };
        var sl = Enumerable.Range(0, 512).Select(i => 0.4 * Math.Sin(i * 0.08)).ToArray();
        var sr = sl.ToArray();
        sat.ProcessBlock(sl, sr, 512, 48000);
        Assert.True(sl.Max(Math.Abs) > 0.05);
    }

    [Fact]
    public void SincResampler_LoudnessLufs_And_WavRoundTrip_WorkAccurately()
    {
        var src = TrackFactory.SynthesizePadBuffer(48000, 4, 120.0);
        var resampled = DspMathHelper.ResampleBuffer(src, 44100, ResampleQuality.PolyphaseSincMedium);
        Assert.Equal(44100, resampled.SampleRate);
        Assert.InRange(resampled.DurationSeconds, src.DurationSeconds - 0.02, src.DurationSeconds + 0.02);

        LoudnessHelper.NormalizeToLufsWithCeiling(resampled, -14.0, -1.0);
        var rep = LoudnessHelper.Measure(resampled);
        Assert.InRange(rep.IntegratedLufs, -15.5, -12.5);
        Assert.True(rep.TruePeakDbTp <= -0.85, $"True peak {rep.TruePeakDbTp:F2} exceeded ceiling.");

        string tmpDir = Path.Combine(Path.GetTempPath(), $"lumina_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            string wav24 = Path.Combine(tmpDir, "master24.wav");
            var opts = new ExportOptionsObject
            {
                TargetSampleRate = 44100,
                BitDepth = ExportBitDepth.Int24,
                Dither = DitherMode.ShibataNoiseShaped
            };
            AudioFileHelper.WriteWav(resampled, wav24, opts);
            var decoded = AudioFileHelper.ReadWav(wav24);
            Assert.Equal(44100, decoded.SampleRate);
            Assert.Equal(resampled.FrameCount, decoded.FrameCount);
        }
        finally
        {
            Directory.Delete(tmpDir, true);
        }
    }

    [Fact]
    public void ExportController_Renders_MultiFormat_WrapRemainder_DDP_And_DawProject()
    {
        var project = TrackFactory.CreateStarterProject();
        using var transport = new TransportController(project);
        using var engine = new AudioEngineController(project, transport);
        using var projCtrl = new ProjectController(project);
        using var exportCtrl = new ExportController(engine);

        string tmpDir = Path.Combine(Path.GetTempPath(), $"lumina_exp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var opts = new ExportOptionsObject
            {
                TargetSampleRate = 48000,
                BitDepth = ExportBitDepth.Int24,
                Dither = DitherMode.PowRNoiseShaped,
                NormalizeLufs = true,
                TargetLufs = -14.0,
                TruePeakCeilingDb = -1.0,
                WrapRemainderLoop = true,
                WriteDdpCueSheet = true,
                SimultaneousFormats = ["wav", "flac", "mp3"]
            };

            string basePath = Path.Combine(tmpDir, "mix_loop");
            var report = exportCtrl.ExportMaster(basePath, opts, 0.0, 4.0);

            Assert.Contains(report.OutputFiles, f => f.EndsWith(".wav"));
            Assert.Contains(report.OutputFiles, f => f.EndsWith(".flac"));
            Assert.Contains(report.OutputFiles, f => f.EndsWith(".mp3"));
            Assert.Contains(report.OutputFiles, f => f.EndsWith(".cue"));
            Assert.All(report.OutputFiles, f => Assert.True(File.Exists(f) && new FileInfo(f).Length > 100));

            string dawProj = Path.Combine(tmpDir, "session.dawproject");
            projCtrl.ExportDawProject(dawProj);
            Assert.True(File.Exists(dawProj) && new FileInfo(dawProj).Length > 100);
        }
        finally
        {
            Directory.Delete(tmpDir, true);
        }
    }

    [Fact]
    public void GitStyleVersioning_Diff_And_SingleTrackRollback_PreserveOtherTracks()
    {
        var project = TrackFactory.CreateStarterProject();
        using var ctrl = new ProjectController(project);
        string rootId = project.HeadCommitId!;

        var t0 = project.Tracks[0];
        var t1 = project.Tracks[1];
        double origVol0 = t0.VolumeDb;
        double origVol1 = t1.VolumeDb;

        t0.VolumeDb = -12.5;
        t1.VolumeDb = -1.5;

        var diff = ctrl.DiffWorkingAgainstCommit(rootId);
        Assert.Contains(diff, line => line.Contains(t0.Name));
        Assert.Contains(diff, line => line.Contains(t1.Name));

        // Roll back ONLY track 0 while preserving track 1's new level
        Assert.True(ctrl.RollbackSingleTrackToCommit(rootId, t0.Id));
        Assert.Equal(origVol0, t0.VolumeDb, 1);
        Assert.Equal(-1.5, t1.VolumeDb, 1);
    }

    [Fact]
    public void MidiHelpers_And_SiqlSampleLibrary_WorkEndToEnd()
    {
        var clip = new MidiClipObject { Name = "Euclid" };
        clip.Notes.AddRange(MidiFileHelper.GenerateEuclideanPattern(5, 16, 0.25, 60, 100));
        Assert.Equal(5, clip.Notes.Count);

        int changed = MidiFileHelper.ApplyLogicalTransform(clip, n => n.Pitch == 60, n => n.Pitch += 12);
        Assert.Equal(5, changed);
        Assert.All(clip.Notes, n => Assert.Equal(72, n.Pitch));

        string dbDir = Path.Combine(Path.GetTempPath(), $"lumina_siql_{Guid.NewGuid():N}");
        try
        {
            using var lib = new SampleLibraryHelper(dbDir);
            Assert.True(lib.Search().Count >= 6);
            lib.AddEntry(new SampleCatalogEntry("smp_custom", "Neon Clap", "Drums", 128, "C", "/tmp/clap.wav", "bright crisp"));
            Assert.Single(lib.Search("Neon Clap", "Drums"));
        }
        finally
        {
            if (Directory.Exists(dbDir)) Directory.Delete(dbDir, true);
        }
    }

    [Fact]
    public void LayoutController_Persists_CustomLayouts_In_Siql_And_Snaps_Edges()
    {
        string layoutDir = Path.Combine(Path.GetTempPath(), $"lumina_layouts_{Guid.NewGuid():N}");
        try
        {
            using (var ctrl = new LayoutController(layoutDir))
            {
                Assert.True(ctrl.Layouts.Count >= 4);
                Assert.True(ctrl.SwitchLayout("Wide Arrangement"));

                // Move inspector close to right border -> should snap flush to 1.0
                ctrl.UpdateModuleBounds("inspector", 0.776, 0.004, 0.220, 0.540);
                var insp = ctrl.GetModule("inspector")!;
                Assert.Equal(0.0, insp.Y, 3);
                Assert.Equal(1.0, insp.X + insp.Width, 3);

                var saved = ctrl.SaveCurrentLayout("My Live Rig", "Mixer");
                Assert.Equal("My Live Rig", saved.Name);
            }

            // Reopen SiQL store in a fresh controller instance and verify persistence
            using (var reopened = new LayoutController(layoutDir))
            {
                Assert.Contains(reopened.GetLayoutNames(), n => n == "My Live Rig");
                Assert.True(reopened.SwitchLayout("My Live Rig"));
                Assert.Equal("Mixer", reopened.ActiveLayout.PreferredTab);

                // Toggle hidden browser visibility on/off cleanly
                reopened.ToggleModuleVisibility("browser");
                double wAfterToggle = reopened.GetModule("browser")!.Width;
                reopened.ToggleModuleVisibility("browser");
                Assert.NotEqual(wAfterToggle, reopened.GetModule("browser")!.Width);
            }
        }
        finally
        {
            if (Directory.Exists(layoutDir)) Directory.Delete(layoutDir, true);
        }
    }

    [Fact]
    public void Modulators_DoNotDriftBaseParameters_And_MultiRateLufs_RemainsConsistent()
    {
        var track = TrackFactory.CreateAudioTrack("ModTest");
        var eq = new ParametricEqEffect();
        eq.SetParam("HighGainDb", 2.0);
        track.Effects = [eq];
        track.Modulators.Add(new EnvelopeFollowerObject
        {
            TargetEffectId = eq.Id,
            TargetParameter = "HighGainDb",
            Depth = 4.0,
            Bipolar = false
        });

        var l = new double[256];
        var r = new double[256];
        for (int block = 0; block < 50; block++)
            track.ProcessTrackBlock(l, r, 256, 48000, block * 0.01, 0.0001, block * 0.005, false);

        // Base parameter must remain untouched at 2.0 (zero cumulative runaway drift!)
        Assert.Equal(2.0, eq.GetBaseParam("HighGainDb"), 4);

        // Verify BS.1770 K-weighting produces consistent LUFS across 44.1 kHz and 96 kHz
        var buf48 = TrackFactory.SynthesizePadBuffer(48000, 4, 120.0);
        var buf44 = DspMathHelper.ResampleBuffer(buf48, 44100, ResampleQuality.PolyphaseSincMedium);
        var buf96 = DspMathHelper.ResampleBuffer(buf48, 96000, ResampleQuality.PolyphaseSincMedium);
        double lufs44 = LoudnessHelper.Measure(buf44).IntegratedLufs;
        double lufs96 = LoudnessHelper.Measure(buf96).IntegratedLufs;
        Assert.InRange(Math.Abs(lufs44 - lufs96), 0.0, 0.8);
    }
}
