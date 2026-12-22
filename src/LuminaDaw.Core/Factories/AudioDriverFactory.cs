using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Factories;

/// <summary>
/// Factory probing and instantiating cross-platform audio drivers across Windows, macOS, and Linux.
/// </summary>
public static class AudioDriverFactory
{
    public static List<AudioDriverObject> CreateAllPlatformDrivers() =>
    [
        new PipeWireAudioDriver(),
        new JackAudioDriver(),
        new PulseAudioDriver(),
        new AlsaAudioDriver(),
        new PortAudioDriver(),
        new AsioAudioDriver(),
        new WasapiAudioDriver(exclusive: true),
        new WasapiAudioDriver(exclusive: false),
        new CoreAudioDriver(),
        new NullAudioDriver()
    ];

    public static List<AudioDriverObject> GetAvailableDrivers() =>
        CreateAllPlatformDrivers().Where(d => d.ProbeAvailability()).ToList();

    public static AudioDriverObject Create(AudioDriverKind kind) => kind switch
    {
        AudioDriverKind.PipeWire => new PipeWireAudioDriver(),
        AudioDriverKind.Jack => new JackAudioDriver(),
        AudioDriverKind.PulseAudio => new PulseAudioDriver(),
        AudioDriverKind.Alsa => new AlsaAudioDriver(),
        AudioDriverKind.PortAudio => new PortAudioDriver(),
        AudioDriverKind.Asio => new AsioAudioDriver(),
        AudioDriverKind.WasapiExclusive => new WasapiAudioDriver(true),
        AudioDriverKind.WasapiShared => new WasapiAudioDriver(false),
        AudioDriverKind.CoreAudio => new CoreAudioDriver(),
        AudioDriverKind.Null => new NullAudioDriver(),
        _ => CreateBestAvailable()
    };

    public static AudioDriverObject CreateBestAvailable()
    {
        var available = GetAvailableDrivers();
        if (OperatingSystem.IsWindows())
        {
            return available.FirstOrDefault(d => d.DriverKind == AudioDriverKind.Asio)
                ?? available.FirstOrDefault(d => d.DriverKind == AudioDriverKind.WasapiExclusive)
                ?? new NullAudioDriver();
        }
        if (OperatingSystem.IsMacOS())
        {
            return available.FirstOrDefault(d => d.DriverKind == AudioDriverKind.CoreAudio)
                ?? new NullAudioDriver();
        }
        return available.FirstOrDefault(d => d.DriverKind == AudioDriverKind.PipeWire)
            ?? available.FirstOrDefault(d => d.DriverKind == AudioDriverKind.PulseAudio)
            ?? available.FirstOrDefault(d => d.DriverKind == AudioDriverKind.Jack)
            ?? available.FirstOrDefault(d => d.DriverKind == AudioDriverKind.Alsa)
            ?? new NullAudioDriver();
    }
}
