using LuminaDaw.Core.Objects;

namespace LuminaDaw.Core.Factories;

/// <summary>Factory creating OS MIDI 1.0/2.0/MPE and virtual keyboard drivers.</summary>
public static class MidiDriverFactory
{
    public static VirtualKeyboardMidiDriver CreateDefault() => new();
}
