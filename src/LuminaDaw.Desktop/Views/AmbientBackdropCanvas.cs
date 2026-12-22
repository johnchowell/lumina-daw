using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Helpers;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views;

/// <summary>Full-window GPU SkSL animated mesh gradient backdrop reacting subtly to master audio energy.</summary>
public sealed class AmbientBackdropCanvas : GpuCanvasBase
{
    private readonly StudioUiController _ui;
    private float _smoothedEnergy;

    public AmbientBackdropCanvas(StudioUiController ui)
    {
        _ui = ui;
        IsHitTestVisible = false;
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        float rawEnergy = (float)Math.Clamp((_ui.Engine.Telemetry.MasterPeakL + _ui.Engine.Telemetry.MasterPeakR) * 0.65, 0.0, 1.0);
        float beatPulse = AnimationHelper.BeatPulse(_ui.Transport.CurrentBeat, _ui.Transport.IsPlaying) * 0.25f;
        _smoothedEnergy += (rawEnergy + beatPulse - _smoothedEnergy) * (float)Math.Min(1.0, dt * 8.0);
        SkiaLightingHelper.DrawAnimatedMeshBackground(canvas, bounds, timeSec, _smoothedEnergy, _ui.Theme);
    }
}
