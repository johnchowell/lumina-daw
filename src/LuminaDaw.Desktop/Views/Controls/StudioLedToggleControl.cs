using Avalonia;
using Avalonia.Input;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views.Controls;

/// <summary>
/// Custom GPU-rendered hardware LED toggle switch replacing stock web-style CheckBoxes.
/// Features recessed machined bezel, illuminated neon LED bar, and crisp ON/OFF readout.
/// </summary>
public sealed class StudioLedToggleControl : GpuCanvasBase
{
    private readonly ThemePaletteObject _theme;
    private bool _isChecked;
    private bool _isHovered;

    public string Label { get; set; }
    public SKColor AccentColor { get; set; }
    public event Action<bool>? CheckedChanged;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;
            _isChecked = value;
            InvalidateVisual();
            CheckedChanged?.Invoke(_isChecked);
        }
    }

    public StudioLedToggleControl(ThemePaletteObject theme, string label, bool initial = false, SKColor? accent = null)
    {
        _theme = theme;
        Label = label;
        _isChecked = initial;
        AccentColor = accent ?? theme.AccentPink;
        Height = 24;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _isHovered = true;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _isHovered = false;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        IsChecked = !IsChecked;
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        bool bloom = _theme.EffectsTier != VisualEffectsTier.ReducedMotion;
        var rect = new SKRect(0.5f, 0.5f, bounds.Width - 0.5f, bounds.Height - 0.5f);

        // Machined switch housing
        var bgTop = _isChecked ? new SKColor(22, 32, 58, 240) : new SKColor(10, 15, 30, 232);
        var bgBot = new SKColor(5, 8, 18, 245);
        using var fill = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, rect.Top), new SKPoint(0, rect.Bottom), [bgTop, bgBot], SKShaderTileMode.Clamp)
        };
        canvas.DrawRoundRect(rect, 2f, 2f, fill);

        // Crisp hairline border
        SKColor borderCol = _isChecked ? AccentColor.WithAlpha(180)
            : _isHovered ? _theme.AccentBlue.WithAlpha(140)
            : new SKColor(148, 163, 184, 48);
        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = borderCol };
        canvas.DrawRoundRect(rect, 2f, 2f, border);

        // Slim left LED slit (2px thin precision indicator)
        var ledRect = new SKRect(6, 5, 8, bounds.Height - 5);
        if (_isChecked)
        {
            if (bloom)
            {
                using var glow = new SKPaint
                {
                    Color = AccentColor.WithAlpha(175),
                    MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4.5f)
                };
                canvas.DrawRect(ledRect, glow);
            }
            using var ledOn = new SKPaint { Color = AccentColor, IsAntialias = true };
            canvas.DrawRect(ledRect, ledOn);
        }
        else
        {
            using var ledOff = new SKPaint { Color = new SKColor(30, 41, 59, 220) };
            canvas.DrawRect(ledRect, ledOff);
        }

        // Uppercase studio label
        using var labelFont = new SKFont(_theme.UiTypeface, 10f);
        using var labelPaint = new SKPaint { IsAntialias = true, Color = _isChecked ? _theme.TextPrimary : _theme.TextMuted };
        canvas.DrawText(Label, 17, bounds.MidY + 3.5f, labelFont, labelPaint);

        // Right hardware state badge (ON / OFF)
        var badgeRect = new SKRect(bounds.Width - 34, 4, bounds.Width - 5, bounds.Height - 4);
        using var badgeBg = new SKPaint { Color = _isChecked ? AccentColor.WithAlpha(42) : new SKColor(5, 9, 18, 220) };
        canvas.DrawRoundRect(badgeRect, 1.5f, 1.5f, badgeBg);
        using var badgeRim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = _isChecked ? AccentColor : new SKColor(100, 116, 139, 70) };
        canvas.DrawRoundRect(badgeRect, 1.5f, 1.5f, badgeRim);
        SkiaLightingHelper.DrawCenteredText(canvas, _isChecked ? "ON" : "OFF", badgeRect.MidX, badgeRect.MidY + 3.2f, 8.2f,
            _isChecked ? AccentColor : _theme.TextMuted, _theme.MonoTypeface);
    }
}
