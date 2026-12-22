namespace LuminaDaw.Core.Objects;

public enum AudioDriverKind
{
    Auto,
    PipeWire,
    Jack,
    Alsa,
    PulseAudio,
    PortAudio,
    WasapiExclusive,
    WasapiShared,
    Asio,
    CoreAudio,
    Null
}

public sealed class AudioDeviceInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = "Default Audio Device";
    public AudioDriverKind DriverKind { get; set; }
    public int InputChannels { get; set; } = 2;
    public int OutputChannels { get; set; } = 2;
    public int DefaultSampleRate { get; set; } = 48000;
    public double ReportedLatencyMs { get; set; } = 5.3;
    public bool IsDefault { get; set; }
}

public delegate void AudioCallbackDelegate(float[] interleavedOutput, int frames, int channels, int sampleRate);

/// <summary>Abstract base cross-platform audio driver contract.</summary>
public abstract class AudioDriverObject : DomainObject, IDisposable
{
    public abstract AudioDriverKind DriverKind { get; }
    public abstract string PlatformName { get; }
    public int SampleRate { get; protected set; } = 48000;
    public int BufferSize { get; protected set; } = 256;
    public int Channels { get; protected set; } = 2;
    public bool IsRunning { get; protected set; }
    public int XRunCount { get; protected set; }
    public double RoundTripLatencyMs => SampleRate > 0 ? (BufferSize * 2.0 / SampleRate) * 1000.0 : 0.0;
    public string StatusMessage { get; protected set; } = "Ready";

    public abstract bool ProbeAvailability();
    public abstract List<AudioDeviceInfo> EnumerateDevices();
    public abstract bool Open(string? deviceId, int sampleRate, int bufferSize, AudioCallbackDelegate callback);
    public abstract void Start();
    public abstract void Stop();
    public abstract void Close();

    public virtual void Dispose()
    {
        Stop();
        Close();
    }
}

public sealed record MidiEventMessage(int Status, int Data1, int Data2, double TimestampSeconds, int Channel = 0)
{
    public bool IsNoteOn => (Status & 0xF0) == 0x90 && Data2 > 0;
    public bool IsNoteOff => (Status & 0xF0) == 0x80 || ((Status & 0xF0) == 0x90 && Data2 == 0);
    public bool IsControlChange => (Status & 0xF0) == 0xB0;
    public bool IsPitchBend => (Status & 0xF0) == 0xE0;
}

/// <summary>Abstract base cross-platform MIDI 1.0 / MIDI 2.0 / MPE input driver.</summary>
public abstract class MidiDriverObject : DomainObject, IDisposable
{
    public abstract string BackendName { get; }
    public bool SupportsMidi2Ump { get; protected set; }
    public bool SupportsMpe { get; protected set; } = true;
    public event Action<MidiEventMessage>? MessageReceived;

    public abstract List<string> EnumerateInputs();
    public abstract bool OpenInput(string? portName);
    public abstract void Close();

    protected void RaiseMessage(MidiEventMessage msg) => MessageReceived?.Invoke(msg);
    public virtual void Dispose() => Close();
}
