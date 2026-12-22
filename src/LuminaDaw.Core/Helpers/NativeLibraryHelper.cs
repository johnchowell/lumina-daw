using System.Runtime.InteropServices;

namespace LuminaDaw.Core.Helpers;

/// <summary>
/// Cross-platform native audio library probe and P/Invoke bindings (PulseAudio/PipeWire, ALSA, JACK, PortAudio).
/// </summary>
public static partial class NativeLibraryHelper
{
    public static bool CanLoad(string libraryName)
    {
        if (NativeLibrary.TryLoad(libraryName, out nint handle))
        {
            NativeLibrary.Free(handle);
            return true;
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PaSampleSpec
    {
        public int Format;
        public uint Rate;
        public byte Channels;
    }

    [DllImport("libpulse-simple.so.0", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    public static extern nint pa_simple_new(
        nint server,
        string name,
        int dir,
        nint dev,
        string streamName,
        ref PaSampleSpec ss,
        nint map,
        nint attr,
        out int error);

    [DllImport("libpulse-simple.so.0", CallingConvention = CallingConvention.Cdecl)]
    public static extern int pa_simple_write(nint s, float[] data, nuint bytes, out int error);

    [DllImport("libpulse-simple.so.0", CallingConvention = CallingConvention.Cdecl)]
    public static extern void pa_simple_free(nint s);
}
