using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using LuminaDaw.Desktop.Helpers;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views;

/// <summary>
/// Abstract hardware-accelerated Skia GPU canvas base control.
/// Subclasses override RenderSkia() to draw shaders, gradients, lighting, waveforms, and meters directly on GPU.
/// </summary>
public abstract class GpuCanvasBase : Control
{
    private double _lastFrameTime;

    private sealed class SkiaDrawOp : ICustomDrawOperation
    {
        private readonly GpuCanvasBase _owner;
        public Rect Bounds { get; }

        public SkiaDrawOp(GpuCanvasBase owner, Rect bounds)
        {
            _owner = owner;
            Bounds = bounds;
        }

        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => Bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature is null) return;

            using var lease = leaseFeature.Lease();
            var canvas = lease.SkCanvas;
            double now = AnimationHelper.ElapsedSeconds;
            double dt = _owner._lastFrameTime <= 0 ? 0.016 : Math.Clamp(now - _owner._lastFrameTime, 0.001, 0.05);
            _owner._lastFrameTime = now;

            canvas.Save();
            var skRect = new SKRect(0, 0, (float)Bounds.Width, (float)Bounds.Height);
            canvas.ClipRect(skRect);
            _owner.RenderSkia(canvas, skRect, now, dt);
            canvas.Restore();
        }
    }

    public override void Render(DrawingContext context)
    {
        context.Custom(new SkiaDrawOp(this, new Rect(0, 0, Bounds.Width, Bounds.Height)));
    }

    protected abstract void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt);
}
