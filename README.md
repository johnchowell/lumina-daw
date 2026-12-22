# LuminaDAW

![version](https://img.shields.io/badge/version-1.0.0-2ea043)

Cross-platform, hardware-accelerated Digital Audio Workstation built on **.NET 10 LTS** (`net10.0`) and **Avalonia UI + SkiaSharp**.

## Architecture (Factory / Helper / Controller / Object)

- `src/LuminaDaw.Core/` — 64-bit floating-point audio engine, DSP effects, synthesizers, drivers, codecs, and SiQL sample catalog.
  - `Objects/` — Inheritance hierarchy (`DomainObject`, `MediaClipObject`, `TrackObject`, `EffectNodeObject`, `SynthEngineObject`, `ModulatorObject`, `AudioDriverObject`, `MidiDriverObject`, `CodecObject`, `ProjectObject`).
  - `Helpers/` — `DspMathHelper` (Sinc SRC, TPDF/POW-r/Shibata dither), `LoudnessHelper` (ITU-R BS.1770-4 LUFS & 4x True Peak), `FftHelper`, `AudioFileHelper` (WAV/RF64/BWF, FFmpeg, Wrap Remainder, Auto-Tail, DDP CUE), `MidiFileHelper` (Euclidean, Logical Editor, SMF), `SampleLibraryHelper` (SiQL via `Web.Library.Siql`), `UndoTreeHelper` (Git-style diff & `.dawproject`).
  - `Factories/` — `AudioDriverFactory`, `MidiDriverFactory`, `CodecFactory`, `EffectFactory`, `TrackFactory`.
  - `Controllers/` — `BaseController`, `TransportController`, `AudioEngineController`, `ProjectController`, `ExportController`, `MidiController`, `LibraryController`.
- `src/LuminaDaw.Desktop/` — GPU-accelerated desktop shell for Windows (DX11/Vulkan), macOS (Metal/OpenGL), and Linux (Vulkan/GLX/EGL) with SkSL animated mesh gradients, glassmorphism, emissive glow/bloom, and spring animations.
- `tests/LuminaDaw.Tests/` — Automated xUnit verification suite.

## Build and Run

```bash
dotnet build
dotnet test
dotnet run --project src/LuminaDaw.Desktop
```
