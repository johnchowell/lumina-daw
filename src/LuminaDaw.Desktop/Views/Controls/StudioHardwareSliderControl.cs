using Avalonia.Input;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views.Controls;

/// <summary>
/// Custom GPU-rendered precision horizontal studio parameter fader replacing stock Sliders.
/// Draws calibrated tick marks, Blue/Pink/Yellow neon level track, and machined metallic thumb cap.
/// </summary>
public sealed class StudioHardwareSliderControl : GpuCanvasBase
{
    private readonly ThemePaletteObject _theme;
    private double _value;
    private bool _dragging;

    public string Label { get; set; }
    public double Minimum { get; set; }
    public double Maximum { get; set; } = 1.0;
    public double DefaultValue { get; set; }
    public Func<double, string> ValueFormatter { get; set; }
    public event Action<double>? ValueChanged;

    public double Value
    {
        get => _value;
        set
        {
            double clamped = Math.Clamp(value, Minimum, Maximum);
            if (Math.Abs(_value - clamped) < 1e-6) return;
            _value = clamped;
            InvalidateVisual();
            ValueChanged?.Invoke(_value);
        }
    }

    public StudioHardwareSliderControl(
        ThemePaletteObject theme,
        string label,
        double min,
        double max,
        double initial,
        Func<double, string>? formatter = null)
    {
        _theme = theme;
        Label = label;
        Minimum = min;
        Maximum = max;
        DefaultValue = initial;
        _value = Math.Clamp(initial, min, max);
        ValueFormatter = formatter ?? (v => $"{v * 100:F0}%");
        Height = 40;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.ClickCount >= 2)
        {
            Value = DefaultValue;
            return;
        }
        _dragging = true;
        UpdateFromPointer(e.GetPosition(this).X);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) UpdateFromPointer(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
    }

    private void UpdateFromPointer(double x)
    {
        double left = 8.0;
        double right = Math.Max(left + 20.0, Bounds.Width - 8.0);
        double norm = Math.Clamp((x - left) / (right - left), 0.0, 1.0);
        Value = Minimum + norm * (Maximum - Minimum);
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        bool bloom = _theme.EffectsTier != VisualEffectsTier.ReducedMotion;
        float w = bounds.Width;

        // Top parameter label & neon readout
        using var lblFont = new SKFont(SKTypeface.Default, 10f);
        using var lblPaint = new SKPaint { IsAntialias = true, Color = _theme.TextMuted };
        canvas.DrawText(Label.ToUpperInvariant(), 2, 11, lblFont, lblPaint);

        string valStr = ValueFormatter(_value);
        using var valFont = new SKFont(SKTypeface.Default, 10.5f);
        using var valPaint = new SKPaint { IsAntialias = true, Color = _theme.AccentYellow, TextSize = 10.5f };
        float vw = valPaint.MeasureText(valStr);
        canvas.DrawText(valStr, w - vw - 2, 11, valFont, valPaint);

        // Recessed hardware fader track
        float trackLeft = 8f;
        float trackRight = Math.Max(trackLeft + 16f, w - 8f);
        float trackY = 26f;
        var wellRect = new SKRect(trackLeft, trackY - 3.5f, trackRight, trackY + 3.5f);
        using var well = new SKPaint { Color = new SKColor(4, 7, 15, 240) };
        canvas.DrawRoundRect(wellRect, 1.5f, 1.5f, well);
        using var wellRim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = new SKColor(148, 163, 184, 52) };
        canvas.DrawRoundRect(wellRect, 1.5f, 1.5f, wellRim);

        // Subtle tick marks beneath rail
        using var tickPen = new SKPaint { Color = new SKColor(148, 163, 184, 55), StrokeWidth = 1f };
        for (int i = 0; i <= 10; i++)
        {
            float tx = trackLeft + (trackRight - trackLeft) * (i / 10f);
            float th = (i % 5 == 0) ? 4f : 2.5f;
            canvas.DrawLine(tx, trackY + 6f, tx, trackY + 6f + th, tickPen);
        }

        // Illuminated Blue -> Pink -> Yellow value bar
        float norm = (float)Math.Clamp((_value - Minimum) / Math.Max(1e-9, Maximum - Minimum), 0.0, 1.0);
        float thumbX = trackLeft + norm * (trackRight - trackLeft);
        if (thumbX > trackLeft + 1f)
        {
            var fillRect = new SKRect(trackLeft + 1, trackY - 2.2f, thumbX, trackY + 2.2f);
            using var grad = SKShader.CreateLinearGradient(
                new SKPoint(trackLeft, 0), new SKPoint(trackRight, 0),
                [_theme.AccentBlue, _theme.AccentPink, _theme.AccentYellow],
                [0f, 0.65f, 1f], SKShaderTileMode.Clamp);

            if (bloom)
            {
                using var glow = new SKPaint { Shader = grad, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4f) };
                canvas.DrawRect(fillRect, glow);
            }
            using var bar = new SKPaint { Shader = grad };
            canvas.DrawRect(fillRect, bar);
        }

        // Sharp machined metallic thumb cap with laser yellow centerline
        var cap = new SKRect(thumbX - 5.5f, trackY - 8.5f, thumbX + 5.5f, trackY + 8.5f);
        using var capGrad = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(new SKPoint(cap.Left, cap.Top), new SKPoint(cap.Left, cap.Bottom),
                [SKColor.Parse("#F1F5F9"), SKColor.Parse("#475569"), SKColor.Parse("#1E293B")], SKShaderTileMode.Clamp)
        };
        canvas.DrawRoundRect(cap, 1.5f, 1.5f, capGrad);
        using var capBorder = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f, Color = _dragging ? _theme.AccentYellow : _theme.AccentBlue };
        canvas.DrawRoundRect(cap, 1.5f, 1.5f, capBorder);
        using var centerLine = new SKPaint { Color = _theme.AccentYellow, StrokeWidth = 1.6f };
        canvas.DrawLine(thumbX, cap.Top + 2.5f, thumbX, cap.Bottom - 2.5f, centerLine);
    }
}
