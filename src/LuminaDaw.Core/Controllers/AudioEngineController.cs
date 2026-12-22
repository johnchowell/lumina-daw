using LuminaDaw.Core.Factories;
using LuminaDaw.Core.Helpers;
using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Controllers;

public sealed class LiveMeterSnapshot
{
    public double MasterPeakL { get; set; }
    public double MasterPeakR { get; set; }
    public double MomentaryLufs { get; set; } = -60.0;
    public double TruePeakDbTp { get; set; } = -60.0;
    public double PhaseCorrelation { get; set; } = 1.0;
    public float[] SpectrumBandsDb { get; } = Enumerable.Repeat(-78f, 48).ToArray();
    public float[] GoniometerX { get; } = new float[128];
    public float[] GoniometerY { get; } = new float[128];
}

/// <summary>
/// Real-time 64-bit audio engine managing driver hot-swapping, multitrack summing, Control Room Reference A/B, and live FFT/LUFS telemetry.
/// </summary>
public sealed class AudioEngineController : BaseController
{
    private readonly TransportController _transport;
    public ProjectObject Project { get; private set; }
    public AudioDriverObject ActiveDriver { get; private set; }
    public List<AudioDriverObject> AvailableDrivers { get; }
    public LiveMeterSnapshot Telemetry { get; } = new();

    private double[] _trackL = new double[4096];
    private double[] _trackR = new double[4096];
    private double[] _mixL = new double[4096];
    private double[] _mixR = new double[4096];
    private double[] _fftRing = new double[1024];
    private int _fftWritePos;
    private int _refPlayCursor;
    private double _metronomePhase;
    private int _lastMetronomeBeat = -1;

    public AudioEngineController(ProjectObject project, TransportController transport)
    {
        Project = project;
        _transport = transport;
        AvailableDrivers = AudioDriverFactory.CreateAllPlatformDrivers();
        ActiveDriver = AudioDriverFactory.CreateBestAvailable();
    }

    public bool StartEngine(int sampleRate = 48000, int bufferSize = 256)
    {
        Project.SampleRate = sampleRate;
        bool opened = ActiveDriver.Open(null, sampleRate, bufferSize, OnAudioCallback);
        if (!opened && ActiveDriver.DriverKind != AudioDriverKind.Null)
        {
            ActiveDriver.Dispose();
            ActiveDriver = new NullAudioDriver();
            ActiveDriver.Open(null, sampleRate, bufferSize, OnAudioCallback);
        }
        ActiveDriver.Start();
        RaiseStateChanged();
        return true;
    }

    public bool SwitchDriver(AudioDriverKind kind, int sampleRate, int bufferSize)
    {
        ActiveDriver.Stop();
        ActiveDriver.Close();
        ActiveDriver.Dispose();

        ActiveDriver = AudioDriverFactory.Create(kind);
        bool ok = StartEngine(sampleRate, bufferSize);
        RaiseStateChanged();
        return ok;
    }

    public void ToggleControlRoomMono()
    {
        Project.MasterBus.MonoCheck = !Project.MasterBus.MonoCheck;
        RaiseStateChanged();
    }

    public void ToggleControlRoomDim()
    {
        Project.MasterBus.DimActive = !Project.MasterBus.DimActive;
        RaiseStateChanged();
    }

    public void ToggleReferenceSolo()
    {
        Project.MasterBus.ReferenceSolo = !Project.MasterBus.ReferenceSolo;
        RaiseStateChanged();
    }

    /// <summary>Renders 64-bit float master stereo audio for both real-time playback and offline bounce.</summary>
    public void RenderFrames64(double[] outL, double[] outR, int frames, int sampleRate, double startBeat, bool includeControlRoom)
    {
        if (_trackL.Length < frames) { _trackL = new double[frames]; _trackR = new double[frames]; }
        Array.Clear(outL, 0, frames);
        Array.Clear(outR, 0, frames);

        double beatsPerSample = (Project.Bpm / 60.0) / Math.Max(1, sampleRate);
        bool anySolo = Project.Tracks.Any(t => t.IsSolo);

        if (includeControlRoom && Project.MasterBus.ReferenceSolo && Project.ReferenceTrack is not null)
        {
            var rBuf = Project.ReferenceTrack;
            for (int i = 0; i < frames; i++)
            {
                int idx = _refPlayCursor % Math.Max(1, rBuf.FrameCount);
                outL[i] = rBuf.Samples[0][idx];
                outR[i] = rBuf.Channels > 1 ? rBuf.Samples[1][idx] : outL[i];
                _refPlayCursor++;
            }
            UpdateLiveTelemetry(outL, outR, frames);
            return;
        }

        foreach (var track in Project.Tracks)
        {
            track.ProcessTrackBlock(_trackL, _trackR, frames, sampleRate, startBeat, beatsPerSample, _transport.ElapsedTimeSeconds, anySolo);
            for (int i = 0; i < frames; i++)
            {
                outL[i] += _trackL[i];
                outR[i] += _trackR[i];
            }
        }

        // Optional crisp click metronome on quarter beats
        if (includeControlRoom && _transport.IsPlaying && _transport.MetronomeEnabled)
        {
            for (int i = 0; i < frames; i++)
            {
                double b = startBeat + i * beatsPerSample;
                int bi = (int)Math.Floor(b);
                if (bi != _lastMetronomeBeat)
                {
                    _lastMetronomeBeat = bi;
                    _metronomePhase = 1.0;
                }
                if (_metronomePhase > 0.001)
                {
                    double freq = (bi % Project.TimeSigNumerator == 0) ? 1480.0 : 980.0;
                    double click = Math.Sin(b * freq * 0.25) * _metronomePhase * 0.16;
                    outL[i] += click;
                    outR[i] += click;
                    _metronomePhase *= 0.992;
                }
            }
        }

        // Master bus insert chain
        foreach (var fx in Project.MasterBus.Effects)
            fx.ProcessBlock(outL, outR, frames, sampleRate);

        double masterGain = DspMathHelper.DbToLinear(Project.MasterBus.VolumeDb);
        if (includeControlRoom && Project.MasterBus.DimActive)
            masterGain *= DspMathHelper.DbToLinear(Project.MasterBus.DimDb);

        for (int i = 0; i < frames; i++)
        {
            double l = outL[i] * masterGain;
            double r = outR[i] * masterGain;
            if (includeControlRoom && Project.MasterBus.MonoCheck)
            {
                double m = 0.5 * (l + r);
                l = r = m;
            }
            outL[i] = l;
            outR[i] = r;
        }

        if (includeControlRoom) UpdateLiveTelemetry(outL, outR, frames);
    }

    private void OnAudioCallback(float[] interleavedOut, int frames, int channels, int sampleRate)
    {
        if (_mixL.Length < frames) { _mixL = new double[frames]; _mixR = new double[frames]; }

        if (_transport.IsPlaying)
        {
            double startBeat = _transport.AdvanceByFrames(frames, sampleRate);
            RenderFrames64(_mixL, _mixR, frames, sampleRate, startBeat, includeControlRoom: true);
        }
        else
        {
            // Still render armed MIDI synths for live QWERTY/MIDI playing while stopped!
            Array.Clear(_mixL, 0, frames);
            Array.Clear(_mixR, 0, frames);
            foreach (var mt in Project.Tracks.OfType<MidiTrackObject>())
            {
                Array.Clear(_trackL, 0, frames);
                Array.Clear(_trackR, 0, frames);
                mt.Instrument.RenderBlock(_trackL, _trackR, frames, sampleRate);
                double g = DspMathHelper.DbToLinear(mt.VolumeDb);
                for (int i = 0; i < frames; i++)
                {
                    _mixL[i] += _trackL[i] * g;
                    _mixR[i] += _trackR[i] * g;
                }
            }
            UpdateLiveTelemetry(_mixL, _mixR, frames);
        }

        for (int i = 0; i < frames; i++)
        {
            float l = (float)Math.Clamp(_mixL[i], -1.0, 1.0);
            float r = (float)Math.Clamp(_mixR[i], -1.0, 1.0);
            interleavedOut[i * channels] = l;
            if (channels > 1) interleavedOut[i * channels + 1] = r;
        }
    }

    private void UpdateLiveTelemetry(double[] l, double[] r, int frames)
    {
        double pkL = 0.0, pkR = 0.0, sq = 0.0;
        for (int i = 0; i < frames; i++)
        {
            double al = Math.Abs(l[i]), ar = Math.Abs(r[i]);
            if (al > pkL) pkL = al;
            if (ar > pkR) pkR = ar;
            double mono = 0.5 * (l[i] + r[i]);
            sq += l[i] * l[i] + r[i] * r[i];
            _fftRing[_fftWritePos] = mono;
            _fftWritePos = (_fftWritePos + 1) % _fftRing.Length;
        }

        Telemetry.MasterPeakL = Math.Max(pkL, Telemetry.MasterPeakL * 0.86);
        Telemetry.MasterPeakR = Math.Max(pkR, Telemetry.MasterPeakR * 0.86);
        double energy = sq / Math.Max(1, frames * 2);
        double instLufs = energy <= 1e-12 ? -70.0 : -0.691 + 10.0 * Math.Log10(energy);
        Telemetry.MomentaryLufs = Telemetry.MomentaryLufs * 0.85 + instLufs * 0.15;
        Telemetry.TruePeakDbTp = Math.Max(DspMathHelper.LinearToDb(Math.Max(pkL, pkR)), Telemetry.TruePeakDbTp - 0.35);
        Telemetry.PhaseCorrelation = FftHelper.ComputePhaseCorrelation(l, r, frames);

        FftHelper.ComputeLogBands(_fftRing, Telemetry.SpectrumBandsDb);

        int gLen = Telemetry.GoniometerX.Length;
        int step = Math.Max(1, frames / gLen);
        for (int i = 0; i < gLen; i++)
        {
            int idx = Math.Min(frames - 1, i * step);
            // Rotate 45 deg for classic M/S goniometer
            Telemetry.GoniometerX[i] = (float)((l[idx] - r[idx]) * 0.7071);
            Telemetry.GoniometerY[i] = (float)((l[idx] + r[idx]) * 0.7071);
        }
    }

    public override void Dispose()
    {
        ActiveDriver.Dispose();
    }
}
