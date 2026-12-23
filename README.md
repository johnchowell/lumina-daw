# LuminaDAW

![.NET 10](https://img.shields.io/badge/.NET-10.0%20LTS-00B4FF)
![Avalonia](https://img.shields.io/badge/Avalonia-11.3%20%2B%20SkiaSharp-FF2E97)
![License](https://img.shields.io/badge/license-MIT-FFD60A)

LuminaDAW is a cross-platform, hardware-accelerated Digital Audio Workstation built with **.NET 10 LTS** (`net10.0`), **Avalonia UI 11.3**, and **SkiaSharp**. It combines a 64-bit floating-point audio engine, built-in DSP processors, calibrated loudness metering, and a modular studio interface where every workspace panel moves and resizes freely.

---

## Screenshots

### Timeline Workspace
![Timeline Workspace](docs/screenshots/lumina_timeline.png)

### Mixer Console & Track Inspector
![Mixer Console](docs/screenshots/lumina_mixer.png)

### Piano Roll (MPE & Velocity Lane)
![Piano Roll](docs/screenshots/lumina_pianoroll.png)

### Mastering & Multi-Format Export Suite
![Mastering & Export Suite](docs/screenshots/lumina_export.png)

---

## Key Features

### 64-Bit Audio Engine & DSP
- **64-bit floating-point summing** with real-time mixer telemetry, thread-safe track snapshots, and offline render isolation.
- **Built-in synthesizers and MIDI tools**: polyphonic MPE synthesizer, drum synthesis, Euclidean pattern generator, scale-aware Piano Roll, and interactive velocity editing.
- **Seven built-in DSP processors** with live parameter controls, non-destructive modulation offsets, dry/wet mix, delta/null solo, auto-gain matching, A/B state morphing, Mid-Side / L / R routing, and up to 8x zero-allocation oversampling:
  - Parametric EQ (`Lumina EQ`)
  - Dynamics Compressor (`Prism Comp`)
  - Tape Saturation (`Solaris Tape`)
  - Algorithmic Reverb (`Nebula Verb`)
  - Stereo Ping-Pong Delay (`Echo Pulse`)
  - Lookahead True-Peak Limiter (`Master True-Peak Limiter`)
  - Stereo Width & Imaging Processor
- **Modular Modulation System**: attach and remove LFO, Envelope Follower, and Step Modulator sources on any track without drifting base effect values.

### Calibrated Metering & Analysis
- **ITU-R BS.1770-4 / EBU R128 loudness measurement** with sample-rate-accurate bilinear K-weighting across 44.1 kHz to 192 kHz.
- **4x Catmull-Rom inter-sample True Peak metering** and stereo phase correlation readout.
- **Real-time FFT spectrum analyzer** with calibrated dB (`0` to `-72 dB`) and Hz (`60` to `16k`) axes plus a 1:1 goniometer with L/R diagonal guides.
- **Control Room monitoring**: instant Mono check, `-18 dB` Dim, and Reference Solo switches.

### Mastering & Multi-Format Export
- **Offline 64-bit bounce** with configurable sample rate (`44.1` to `192 kHz`), bit depth (`16-bit`, `24-bit`, `32-bit float`, `64-bit float`), windowed Sinc sample-rate conversion, and TPDF / POW-r / Shibata noise-shaped dither.
- **Target integrated LUFS normalization** and True Peak ceiling control.
- **Smart bounce options**: Wrap Remainder (seamless loop tails), Auto-Tail silence detection (`-84 dBFS`), single-pass multi-format export (`WAV` + `FLAC` + `MP3 320k` via FFmpeg), Master-Bus stem export, DDP/CD-Text CUE sheet with ISRC, and `.dawproject` export.

### Modular Hardware-Accelerated Interface
- **Custom GPU-rendered Skia controls**: LED toggle switches, audio-taper faders, hardware sliders, pan knobs, and popup selectors with no stock desktop widgets.
- **Free-form modular layout system**: drag any panel by its top-right grip, resize from any edge or corner with magnetic snapping, restore hidden modules from the `PANELS` menu, and save or switch custom studio layouts in **SiQL**.
- **Embedded studio typography**: defaults to **Lato** + **JetBrains Mono** with live switching across embedded SIL-OFL font profiles (`Lato`, `Barlow Semi`, `Barlow`, `Saira Semi`, `Space Grotesk`).
- **Git-style project versioning**: non-linear undo/redo tree with snapshot branching and diff inspection.

### Drivers & Persistence
- **Audio drivers**: Linux PipeWire native playback (`libpulse-simple.so.0` with automatic headless virtual-clock fallback), plus driver abstractions for ALSA, JACK, Windows ASIO/WASAPI, and macOS CoreAudio.
- **MIDI drivers**: hardware MIDI discovery, virtual QWERTY MIDI keyboard input (`A`–`K` / `W`–`U`, `[` / `]` octave shift), and MPE note expression.
- **SiQL storage**: sample catalog and custom workspace layouts persist in **SiQL** (`Web.Library.Siql`).

---

## Architecture

LuminaDAW uses a strict **Factory / Helper / Controller / Object** directory layout with clean inheritance across both the audio core and the desktop shell.

```text
lumina-daw/
├── LuminaDaw.slnx
├── src/
│   ├── LuminaDaw.Core/
│   │   ├── Objects/        # DomainObject, TrackObject, MediaClipObject, EffectNodeObject,
│   │   │                   # BuiltInEffects, SynthEngineObject, ModulatorObject,
│   │   │                   # AudioDriverObject, PlatformAudioDrivers, CodecObject, ProjectObject
│   │   ├── Helpers/        # DspMathHelper, LoudnessHelper, FftHelper, AudioFileHelper,
│   │   │                   # MidiFileHelper, SampleLibraryHelper, UndoTreeHelper, NativeLibraryHelper
│   │   ├── Factories/      # AudioDriverFactory, MidiDriverFactory, CodecFactory,
│   │   │                   # EffectFactory, TrackFactory
│   │   └── Controllers/    # BaseController, AudioEngineController, TransportController,
│   │                       # ProjectController, ExportController, MidiController, LibraryController
│   └── LuminaDaw.Desktop/
│       ├── Objects/        # ThemePaletteObject, StudioLayoutObject, SpringStateObject
│       ├── Helpers/        # SkiaLightingHelper, AnimationHelper, LayoutStorageHelper
│       ├── Factories/      # PanelFactory
│       ├── Controllers/    # StudioUiController, LayoutController
│       ├── Views/          # MainWindow, GpuCanvasBase, TimelineCanvas, PianoRollCanvas,
│       │                   # MixerCanvas, AnalyzerCanvas, AmbientBackdropCanvas
│       │   └── Controls/   # ModularPanelControl, StudioLedToggleControl,
│       │                   # StudioHardwareSliderControl, StudioSelectorControl
│       └── Assets/Fonts/   # Embedded SIL-OFL studio font families
└── tests/
    └── LuminaDaw.Tests/    # xUnit DSP, loudness, modulation, export, and layout tests
```

---

## Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| `Space` | Play / Pause transport |
| `Home` | Stop and rewind playhead to bar 1 |
| `L` | Toggle loop playback |
| `R` | Toggle record arm |
| `Ctrl+Z` | Undo |
| `Ctrl+Y` / `Ctrl+Shift+Z` | Redo |
| `A` `W` `S` `E` `D` `F` `T` `G` `Y` `H` `U` `J` `K` | Play QWERTY MIDI synth notes |
| `[` / `]` | Shift QWERTY keyboard octave down / up |

---

## Prerequisites

- **.NET 10 SDK** (`net10.0`)
- **[SiQL](https://github.com/johnchowell/SiQL)** and `Web.Library.Siql` (referenced by `src/LuminaDaw.Core/LuminaDaw.Core.csproj` and `LuminaDaw.slnx`)
- **Optional**: `ffmpeg` on `PATH` for multi-format compressed exports (`FLAC`, `MP3`, `AAC`, `Opus`)
- **Optional (Linux)**: PipeWire / PulseAudio (`libpulse-simple.so.0`) for live audio output

---

## Build, Test, and Run

```bash
# Build all projects
dotnet build

# Run the xUnit verification suite
dotnet test

# Launch the desktop workstation
dotnet run --project src/LuminaDaw.Desktop
```

### Command-Line Options

| Flag | Description |
| --- | --- |
| `--software` | Force Avalonia software rendering (useful on headless servers or VMs) |
| `--screenshot <path>` | Render workspace screenshots automatically and exit |

Example headless screenshot capture on Linux:

```bash
xvfb-run -a -s "-screen 0 1600x960x24" \
  src/LuminaDaw.Desktop/bin/Debug/net10.0/LuminaDaw.Desktop \
  --software --screenshot screenshots/lumina_timeline.png
```

---

## License

This project is released under the **MIT License**. See [LICENSE](LICENSE) for full terms.
