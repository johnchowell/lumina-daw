using LuminaDaw.Core.Factories;
using LuminaDaw.Core.Helpers;
using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Controllers;

public sealed record ExportResultReport(
    List<string> OutputFiles,
    LoudnessReport Loudness,
    int RenderedFrames,
    int SampleRate,
    double DurationSeconds);

/// <summary>
/// High-quality offline audio bounce controller:
/// 64-bit summing, Auto-Tail, Wrap Remainder loops, ITU-R BS.1770-4 LUFS normalization,
/// True Peak limiting, Polyphase Sinc SRC, TPDF/Shibata dither, Master-Bus-Aware Stems, DDP CUE, and Multi-Format Single-Pass Export.
/// </summary>
public sealed class ExportController : BaseController
{
    private readonly AudioEngineController _engine;

    public ExportController(AudioEngineController engine)
    {
        _engine = engine;
    }

    public ExportResultReport ExportMaster(string outputBasePathNoExt, ExportOptionsObject options, double startBeat, double endBeat)
    {
        var project = _engine.Project;
        int sr = project.SampleRate;
        double loopBeats = Math.Max(1.0, endBeat - startBeat);
        double loopSeconds = loopBeats * (60.0 / project.Bpm);
        int loopFrames = (int)Math.Round(loopSeconds * sr);
        int extraTailFrames = (options.AutoTailDetect || options.WrapRemainderLoop)
            ? (int)Math.Round(Math.Clamp(options.MaxTailSeconds, 0.5, 16.0) * sr)
            : 0;

        var rawBuffer = RenderOfflineRange(startBeat, loopFrames + extraTailFrames, sr);

        AudioBufferObject processed;
        if (options.WrapRemainderLoop)
            processed = AudioFileHelper.ApplyWrapRemainder(rawBuffer, loopFrames);
        else if (options.AutoTailDetect)
            processed = AudioFileHelper.TrimTailToThreshold(rawBuffer, loopFrames, options.TailThresholdDb);
        else
            processed = rawBuffer;

        if (options.NormalizeLufs)
            LoudnessHelper.NormalizeToLufsWithCeiling(processed, options.TargetLufs, options.TruePeakCeilingDb);

        var finalLoudness = LoudnessHelper.Measure(processed);
        var written = new List<string>();

        var formats = options.SimultaneousFormats.Count > 0 ? options.SimultaneousFormats : ["wav"];
        foreach (string fmt in formats.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string ext = fmt.StartsWith('.') ? fmt.ToLowerInvariant() : "." + fmt.ToLowerInvariant();
            string outPath = outputBasePathNoExt + ext;
            var codec = CodecFactory.ResolveForFormat(ext);
            codec.Encode(processed, outPath, options);
            written.Add(outPath);

            if (options.WriteDdpCueSheet && ext == ".wav")
            {
                AudioFileHelper.WriteDdpCueSheet(outPath, options);
                written.Add(Path.ChangeExtension(outPath, ".cue"));
            }
        }

        RaiseStateChanged();
        return new ExportResultReport(written, finalLoudness, processed.FrameCount, options.TargetSampleRate, processed.DurationSeconds);
    }

    /// <summary>Exports each track as an isolated stem, optionally passing through Master Bus FX.</summary>
    public List<string> ExportStems(string outputFolder, ExportOptionsObject options, double startBeat, double endBeat)
    {
        Directory.CreateDirectory(outputFolder);
        var project = _engine.Project;
        var savedSolos = project.Tracks.ToDictionary(t => t.Id, t => t.IsSolo);
        var written = new List<string>();

        try
        {
            foreach (var track in project.Tracks)
            {
                foreach (var t in project.Tracks) t.IsSolo = (t.Id == track.Id);
                string safeName = string.Concat(track.Name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_'));
                string basePath = Path.Combine(outputFolder, $"Stem_{safeName}");
                var stemOpts = new ExportOptionsObject
                {
                    TargetSampleRate = options.TargetSampleRate,
                    BitDepth = options.BitDepth,
                    Dither = options.Dither,
                    ResampleMode = options.ResampleMode,
                    NormalizeLufs = false,
                    AutoTailDetect = options.AutoTailDetect,
                    WrapRemainderLoop = options.WrapRemainderLoop,
                    SimultaneousFormats = ["wav"]
                };
                var report = ExportMaster(basePath, stemOpts, startBeat, endBeat);
                written.AddRange(report.OutputFiles);
            }
        }
        finally
        {
            foreach (var t in project.Tracks) t.IsSolo = savedSolos[t.Id];
        }

        return written;
    }

    private AudioBufferObject RenderOfflineRange(double startBeat, int totalFrames, int sampleRate)
    {
        _engine.BeginOfflineRender();
        try
        {
            var project = _engine.Project;
            foreach (var mt in project.Tracks.OfType<MidiTrackObject>()) mt.ResetPlaybackState();
            foreach (var fx in project.Tracks.SelectMany(t => t.Effects).Concat(project.MasterBus.Effects)) fx.ResetState();

            var buf = new AudioBufferObject(2, totalFrames, sampleRate, project.Name);
            const int blockSize = 512;
            var blockL = new double[blockSize];
            var blockR = new double[blockSize];
            double beatsPerSample = (project.Bpm / 60.0) / sampleRate;

            int pos = 0;
            while (pos < totalFrames)
            {
                int n = Math.Min(blockSize, totalFrames - pos);
                double blockStartBeat = startBeat + pos * beatsPerSample;
                _engine.RenderFrames64(blockL, blockR, n, sampleRate, blockStartBeat, includeControlRoom: false);
                Array.Copy(blockL, 0, buf.Samples[0], pos, n);
                Array.Copy(blockR, 0, buf.Samples[1], pos, n);
                pos += n;
            }
            return buf;
        }
        finally
        {
            _engine.EndOfflineRender();
        }
    }
}
