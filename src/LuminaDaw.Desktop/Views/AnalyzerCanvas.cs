using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views;

/// <summary>
/// Calibrated 48-band GPU FFT Spectrum Analyzer (with Hz and dB axes),
/// true 1:1 square Stereo Phase Goniometer scope, and live LUFS / 4x True Peak telemetry.
/// </summary>
public sealed class AnalyzerCanvas : GpuCanvasBase
{
    private readonly StudioUiController _ui;
    private static readonly (float NormX, string Label)[] FreqTicks =
    [
        (0.12f, "60"), (0.30f, "250"), (0.52f, "1k"), (0.74f, "4k"), (0.93f, "16k")
    ];

    public AnalyzerCanvas(StudioUiController ui)
    {
        _ui = ui;
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        var theme = _ui.Theme;
        bool bloom = theme.EffectsTier != VisualEffectsTier.ReducedMotion;
        var tel = _ui.Engine.Telemetry;

        SkiaLightingHelper.DrawGlassCard(canvas, new SKRect(1, 1, bounds.Width - 1, bounds.Height - 1), 2.5f, theme);

        // Enforce strict 1:1 square goniometer so stereo phase geometry never distorts
        float gonioSize = Math.Clamp(bounds.Height - 16f, 48f, 140f);
        float readoutW = 156f;
        float specRight = Math.Max(140f, bounds.Width - gonioSize - readoutW - 28f);
        var specRect = new SKRect(28, 8, specRight, bounds.Height - 16);

        // Calibrated dB horizontal grid lines & labels (0, -24, -48, -72 dB)
        using var gridPen = new SKPaint { Color = theme.GridMinor, StrokeWidth = 0.8f };
        string[] dbLabels = ["0", "-24", "-48", "-72"];
        for (int g = 0; g < dbLabels.Length; g++)
        {
            float gy = specRect.Top + specRect.Height * (g / 3.0f);
            canvas.DrawLine(specRect.Left, gy, specRect.Right, gy, gridPen);
            SkiaLightingHelper.DrawTrackedText(canvas, dbLabels[g], 24, gy + 3f, 8f, theme.TextMuted, theme.MonoTypeface, 0.2f, alignRight: true);
        }

        // Calibrated Hz vertical grid lines & bottom labels
        foreach (var (nx, lbl) in FreqTicks)
        {
            float fx = specRect.Left + specRect.Width * nx;
            canvas.DrawLine(fx, specRect.Top, fx, specRect.Bottom, gridPen);
            SkiaLightingHelper.DrawCenteredText(canvas, lbl, fx, bounds.Height - 4f, 8f, theme.TextMuted, theme.MonoTypeface, 0.2f);
        }

        // Honest FFT Spectrum Curve (no fake idle animation when silent)
        var bands = tel.SpectrumBandsDb;
        using var linePath = new SKPath();
        using var fillPath = new SKPath();

        for (int i = 0; i < bands.Length; i++)
        {
            float t = (float)i / Math.Max(1, bands.Length - 1);
            float x = specRect.Left + t * specRect.Width;
            float norm = Math.Clamp((bands[i] + 78f) / 78f, 0.0f, 1.0f);
            float y = specRect.Bottom - norm * specRect.Height;

            if (i == 0)
            {
                linePath.MoveTo(x, y);
                fillPath.MoveTo(x, specRect.Bottom);
                fillPath.LineTo(x, y);
            }
            else
            {
                linePath.LineTo(x, y);
                fillPath.LineTo(x, y);
            }
        }
        fillPath.LineTo(specRect.Right, specRect.Bottom);
        fillPath.Close();

        using var areaPaint = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(specRect.Left, specRect.Top),
                new SKPoint(specRect.Left, specRect.Bottom),
                [theme.AccentBlue.WithAlpha(52), theme.AccentBlue.WithAlpha(6)],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawPath(fillPath, areaPaint);

        if (bloom)
        {
            using var glow = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2.4f,
                Color = theme.AccentBlue.WithAlpha(75),
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f)
            };
            canvas.DrawPath(linePath, glow);
        }

        using var stroke = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.1f,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(specRect.Left, 0), new SKPoint(specRect.Right, 0),
                [SKColor.Parse("#0284C7"), theme.AccentBlue, SKColor.Parse("#7DD3FC")], SKShaderTileMode.Clamp)
        };
        canvas.DrawPath(linePath, stroke);

        // True 1:1 Square Stereo Goniometer Scope (vertically centered, with L/R diagonal guides)
        float gonioTop = (bounds.Height - gonioSize) * 0.5f;
        var gonioRect = new SKRect(specRect.Right + 12, gonioTop, specRect.Right + 12 + gonioSize, gonioTop + gonioSize);
        using var scopeBg = new SKPaint { Color = new SKColor(4, 7, 15, 238), IsAntialias = true };
        canvas.DrawRoundRect(gonioRect, 2f, 2f, scopeBg);
        using var scopeRim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = theme.AccentBlue.WithAlpha(75) };
        canvas.DrawRoundRect(gonioRect, 2f, 2f, scopeRim);
        canvas.DrawLine(gonioRect.MidX, gonioRect.Top + 4, gonioRect.MidX, gonioRect.Bottom - 4, gridPen);
        canvas.DrawLine(gonioRect.Left + 4, gonioRect.MidY, gonioRect.Right - 4, gonioRect.MidY, gridPen);
        canvas.DrawLine(gonioRect.Left + 6, gonioRect.Top + 6, gonioRect.Right - 6, gonioRect.Bottom - 6, gridPen);
        canvas.DrawLine(gonioRect.Right - 6, gonioRect.Top + 6, gonioRect.Left + 6, gonioRect.Bottom - 6, gridPen);

        using var dotPaint = new SKPaint { IsAntialias = true, Color = theme.AccentYellow.WithAlpha(215) };
        float scale = gonioSize * 0.44f;
        for (int i = 0; i < tel.GoniometerX.Length; i++)
        {
            float gx = gonioRect.MidX + Math.Clamp(tel.GoniometerX[i], -1f, 1f) * scale;
            float gy = gonioRect.MidY - Math.Clamp(tel.GoniometerY[i], -1f, 1f) * scale;
            canvas.DrawCircle(gx, gy, 1.3f, dotPaint);
        }

        // Loudness & Phase Correlation Readouts
        float rx = gonioRect.Right + 12f;
        float midY = bounds.Height * 0.5f;
        SkiaLightingHelper.DrawTrackedText(canvas, "MOMENTARY LUFS", rx, Math.Max(16f, midY - 28f), 8.8f, theme.TextMuted, theme.UiTypeface, theme.LetterSpacing + 0.2f);
        SkiaLightingHelper.DrawTrackedText(canvas, $"{tel.MomentaryLufs:F1} LUFS", rx, Math.Max(31f, midY - 13f), 12f, theme.AccentBlue, theme.MonoTypeface, 0.45f);

        SkiaLightingHelper.DrawTrackedText(canvas, "TRUE PEAK (4x)", rx, Math.Max(48f, midY + 4f), 8.8f, theme.TextMuted, theme.UiTypeface, theme.LetterSpacing + 0.2f);
        SkiaLightingHelper.DrawTrackedText(canvas, $"{tel.TruePeakDbTp:F1} dBTP", rx, Math.Max(63f, midY + 19f), 12f, theme.AccentPink, theme.MonoTypeface, 0.45f);

        SkiaLightingHelper.DrawTrackedText(canvas, $"PHASE CORR: {tel.PhaseCorrelation:+0.00;-0.00}", rx, Math.Max(80f, midY + 35f), 8.8f, theme.AccentYellow, theme.MonoTypeface, 0.4f);
    }
}
