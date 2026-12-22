using LuminaDaw.Core.Helpers;

namespace LuminaDaw.Core.Objects;

public enum SynthWaveform { Saw, Triangle, Square, Sine, Supersaw }

/// <summary>
/// Abstract polyphonic synthesizer base class managing voice allocation, ADSR envelopes, and MPE pitch bend.
/// </summary>
public abstract class SynthEngineObject : DomainObject
{
    protected sealed class SynthVoice
    {
        public bool Active;
        public bool Released;
        public int Pitch;
        public double Velocity;
        public double Phase;
        public double Phase2;
        public double Env;
        public double PitchBendSemitones;
        public double AgeSeconds;
        public double FilterZ1;
        public double FilterZ2;
    }

    protected readonly SynthVoice[] Voices = Enumerable.Range(0, 16).Select(_ => new SynthVoice()).ToArray();
    protected readonly object VoiceLock = new();

    public double AttackSeconds { get; set; } = 0.012;
    public double DecaySeconds { get; set; } = 0.25;
    public double SustainLevel { get; set; } = 0.65;
    public double ReleaseSeconds { get; set; } = 0.35;
    public double CutoffHz { get; set; } = 4200.0;
    public double Resonance { get; set; } = 0.28;
    public double MasterGain { get; set; } = 0.45;

    public virtual void NoteOn(int pitch, int velocity, double pitchBendSemitones = 0.0)
    {
        lock (VoiceLock)
        {
            var slot = Voices.FirstOrDefault(v => !v.Active)
                       ?? Voices.OrderByDescending(v => v.AgeSeconds).First();
            slot.Active = true;
            slot.Released = false;
            slot.Pitch = pitch;
            slot.Velocity = Math.Clamp(velocity / 127.0, 0.05, 1.0);
            slot.Phase = 0.0;
            slot.Phase2 = 0.31;
            slot.Env = 0.0;
            slot.AgeSeconds = 0.0;
            slot.PitchBendSemitones = pitchBendSemitones;
            slot.FilterZ1 = slot.FilterZ2 = 0.0;
        }
    }

    public virtual void NoteOff(int pitch)
    {
        lock (VoiceLock)
        {
            foreach (var v in Voices)
            {
                if (v.Active && v.Pitch == pitch)
                    v.Released = true;
            }
        }
    }

    public void AllNotesOff()
    {
        lock (VoiceLock)
        {
            foreach (var v in Voices) v.Active = false;
        }
    }

    public void RenderBlock(double[] left, double[] right, int frames, int sampleRate)
    {
        double dt = 1.0 / sampleRate;
        lock (VoiceLock)
        {
            for (int vIdx = 0; vIdx < Voices.Length; vIdx++)
            {
                var v = Voices[vIdx];
                if (!v.Active) continue;
                RenderVoice(v, left, right, frames, sampleRate, dt);
            }
        }
    }

    protected abstract void RenderVoice(SynthVoice v, double[] left, double[] right, int frames, int sampleRate, double dt);
}

/// <summary>Warm stereo polyphonic subtractive synthesizer with unison detune and resonant filter.</summary>
public sealed class PolySynthObject : SynthEngineObject
{
    public SynthWaveform Waveform { get; set; } = SynthWaveform.Supersaw;
    public double DetuneCents { get; set; } = 12.0;

    public PolySynthObject(string name = "Lumina Poly", SynthWaveform waveform = SynthWaveform.Supersaw)
    {
        Name = name;
        Waveform = waveform;
        ColorHex = "#38BDF8";
    }

    protected override void RenderVoice(SynthVoice v, double[] left, double[] right, int frames, int sampleRate, double dt)
    {
        double baseFreq = DspMathHelper.MidiToHz(v.Pitch + v.PitchBendSemitones);
        double detuneRatio = Math.Pow(2.0, DetuneCents / 1200.0);
        double inc1 = baseFreq * dt;
        double inc2 = baseFreq * detuneRatio * dt;
        double atkStep = dt / Math.Max(0.002, AttackSeconds);
        double relStep = dt / Math.Max(0.01, ReleaseSeconds);
        double cutAlpha = Math.Clamp(2.0 * Math.PI * CutoffHz * dt, 0.01, 0.85);

        for (int i = 0; i < frames; i++)
        {
            v.AgeSeconds += dt;
            if (!v.Released)
            {
                if (v.AgeSeconds < AttackSeconds)
                    v.Env = Math.Min(1.0, v.Env + atkStep);
                else
                    v.Env += (SustainLevel - v.Env) * (dt / Math.Max(0.02, DecaySeconds));
            }
            else
            {
                v.Env -= relStep * Math.Max(0.25, v.Env);
                if (v.Env <= 0.0005)
                {
                    v.Active = false;
                    break;
                }
            }

            v.Phase = (v.Phase + inc1) % 1.0;
            v.Phase2 = (v.Phase2 + inc2) % 1.0;

            double o1 = SampleOsc(v.Phase, Waveform);
            double o2 = SampleOsc(v.Phase2, Waveform);
            double rawL = 0.65 * o1 + 0.35 * o2;
            double rawR = 0.35 * o1 + 0.65 * o2;

            double dynAlpha = Math.Clamp(cutAlpha * (0.35 + 0.85 * v.Env), 0.01, 0.92);
            v.FilterZ1 += dynAlpha * (rawL - v.FilterZ1);
            v.FilterZ2 += dynAlpha * (rawR - v.FilterZ2);

            double amp = v.Env * v.Velocity * MasterGain;
            left[i] += v.FilterZ1 * amp;
            right[i] += v.FilterZ2 * amp;
        }
    }

    private static double SampleOsc(double p, SynthWaveform wf) => wf switch
    {
        SynthWaveform.Sine => Math.Sin(p * Math.PI * 2.0),
        SynthWaveform.Square => p < 0.5 ? 0.8 : -0.8,
        SynthWaveform.Triangle => 1.0 - 4.0 * Math.Abs(p - 0.5),
        SynthWaveform.Supersaw => 0.6 * (2.0 * p - 1.0) + 0.4 * Math.Sin(p * Math.PI * 2.0),
        _ => 2.0 * p - 1.0
    };
}

/// <summary>Synthesized electronic drum kit mapped to GM drum pitches (36 Kick, 38 Snare, 42 CHH, 46 OHH, 39 Clap).</summary>
public sealed class DrumSynthObject : SynthEngineObject
{
    private uint _rng = 0x51A7BEEFu;

    public DrumSynthObject()
    {
        Name = "Pulse Drum Kit";
        ColorHex = "#F472B6";
        MasterGain = 0.72;
    }

    private double NextNoise()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng / (double)uint.MaxValue) * 2.0 - 1.0;
    }

    protected override void RenderVoice(SynthVoice v, double[] left, double[] right, int frames, int sampleRate, double dt)
    {
        for (int i = 0; i < frames; i++)
        {
            v.AgeSeconds += dt;
            double t = v.AgeSeconds;
            double sL = 0.0, sR = 0.0;

            switch (v.Pitch)
            {
                case 36: // Punchy Kick
                    if (t > 0.42) { v.Active = false; return; }
                    double kFreq = 46.0 + 135.0 * Math.Exp(-t * 34.0);
                    v.Phase += kFreq * dt;
                    double kEnv = Math.Exp(-t * 9.5);
                    double click = Math.Exp(-t * 240.0) * 0.35;
                    sL = sR = Math.Tanh((Math.Sin(v.Phase * Math.PI * 2.0) * kEnv + click) * 1.45);
                    break;

                case 38: // Crisp Snare
                case 39: // Clap
                    if (t > 0.30) { v.Active = false; return; }
                    v.Phase += (185.0 * Math.Exp(-t * 14.0)) * dt;
                    double body = Math.Sin(v.Phase * Math.PI * 2.0) * Math.Exp(-t * 22.0) * 0.55;
                    double nEnv = Math.Exp(-t * 16.0);
                    double nL = NextNoise() * nEnv * 0.65;
                    double nR = NextNoise() * nEnv * 0.65;
                    sL = body + nL;
                    sR = body + nR;
                    break;

                case 42: // Closed Hi-Hat
                    if (t > 0.085) { v.Active = false; return; }
                    double chEnv = Math.Exp(-t * 58.0);
                    double rawC = NextNoise();
                    double hpC = rawC - v.FilterZ1;
                    v.FilterZ1 = rawC * 0.72 + v.FilterZ1 * 0.28;
                    sL = hpC * chEnv * 0.42;
                    sR = hpC * chEnv * 0.38;
                    break;

                default: // Open Hat / Percussion
                    if (t > 0.28) { v.Active = false; return; }
                    double ohEnv = Math.Exp(-t * 13.0);
                    double rawO = NextNoise();
                    double hpO = rawO - v.FilterZ1;
                    v.FilterZ1 = rawO * 0.75 + v.FilterZ1 * 0.25;
                    sL = hpO * ohEnv * 0.38;
                    sR = hpO * ohEnv * 0.42;
                    break;
            }

            double amp = v.Velocity * MasterGain;
            left[i] += sL * amp;
            right[i] += sR * amp;
        }
    }
}
