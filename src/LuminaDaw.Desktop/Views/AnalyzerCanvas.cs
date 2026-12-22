using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views;

/// <summary>
/// Real-time 48-band GPU FFT Spectrum Analyzer with neon gradient bloom,
/// stereo phase Goniometer scope, Phase Correlation meter, and LUFS / True Peak telemetry.
/// </summary>
public sealed class AnalyzerCanvas : GpuCanvasBase
{
    private readonly StudioUiController _ui;

    public AnalyzerCanvas(StudioUiController ui)
    {
        _ui = ui;
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        var theme = _ui.Theme;
        bool bloom = theme.EffectsTier != VisualEffectsTier.ReducedMotion;
        var tel = _ui.Engine.Telemetry;

        SkiaLightingHelper.DrawGlassCard(canvas, new SKRect(2, 2, bounds.Width - 2, bounds.Height - 2), 9f, theme);

        float gonioW = Math.Min(138f, bounds.Height - 12f);
        float readoutW = 190f;
        float specRight = Math.Max(140f, bounds.Width - gonioW - readoutW - 24f);
        var specRect = new SKRect(12, 10, specRight, bounds.Height - 10);

        // Spectrum Grid
        using var gridPen = new SKPaint { Color = theme.GridMinor, StrokeWidth = 0.8f };
        for (int g = 1; g <= 3; g++)
        {
            float gy = specRect.Top + specRect.Height * (g / 4f);
            canvas.DrawLine(specRect.Left, gy, specRect.Right, gy, gridPen);
        }

        // Smooth FFT Spectrum Curve + Gradient Area Fill
        var bands = tel.SpectrumBandsDb;
        using var linePath = new SKPath();
        using var fillPath = new SKPath();

        for (int i = 0; i < bands.Length; i++)
        {
            float t = (float)i / Math.Max(1, bands.Length - 1);
            float x = specRect.Left + t * specRect.Width;
            float norm = Math.Clamp((bands[i] + 78f) / 78f, 0.02f, 1.0f);
            // Subtle idle shimmer when stopped so the spectrum glass looks alive
            if (!_ui.Transport.IsPlaying)
                norm = Math.Max(norm, 0.04f + 0.025f * (float)Math.Sin(timeSec * 2.0 + i * 0.28));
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
                new SKPoint(specRect.Right, specRect.Bottom),
                [theme.AccentCyan.WithAlpha(115), theme.AccentViolet.WithAlpha(95), theme.AccentMagenta.WithAlpha(45)],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawPath(fillPath, areaPaint);

        if (bloom)
        {
            using var glow = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 4.5f,
                Color = theme.AccentCyan.WithAlpha(110),
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5f)
            };
            canvas.DrawPath(linePath, glow);
        }

        using var stroke = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.8f,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(specRect.Left, 0), new SKPoint(specRect.Right, 0),
                [theme.AccentCyan, theme.AccentViolet, theme.AccentMagenta], SKShaderTileMode.Clamp)
        };
        canvas.DrawPath(linePath, stroke);

        // Stereo Goniometer Scope
        var gonioRect = new SKRect(specRect.Right + 12, 10, specRect.Right + 12 + gonioW, bounds.Height - 10);
        using var scopeBg = new SKPaint { Color = new SKColor(6, 9, 18, 220), IsAntialias = true };
        canvas.DrawRoundRect(gonioRect, 7f, 7f, scopeBg);
        canvas.DrawLine(gonioRect.MidX, gonioRect.Top + 4, gonioRect.MidX, gonioRect.Bottom - 4, gridPen);
        canvas.DrawLine(gonioRect.Left + 4, gonioRect.MidY, gonioRect.Right - 4, gonioRect.MidY, gridPen);

        using var dotPaint = new SKPaint { IsAntialias = true, Color = theme.AccentCyan.WithAlpha(200) };
        float scale = Math.Min(gonioRect.Width, gonioRect.Height) * 0.44f;
        for (int i = 0; i < tel.GoniometerX.Length; i++)
        {
            float gx = gonioRect.MidX + Math.Clamp(tel.GoniometerX[i], -1f, 1f) * scale;
            float gy = gonioRect.MidY - Math.Clamp(tel.GoniometerY[i], -1f, 1f) * scale;
            canvas.DrawCircle(gx, gy, 1.4f, dotPaint);
        }

        // Loudness & Phase Correlation Readouts
        float rx = gonioRect.Right + 14f;
        using var lblFont = new SKFont(SKTypeface.Default, 10f);
        using var valFont = new SKFont(SKTypeface.Default, 14f);
        using var muted = new SKPaint { IsAntialias = true, Color = theme.TextMuted };
        using var valCyan = new SKPaint { IsAntialias = true, Color = theme.AccentCyan };
        using var valViolet = new SKPaint { IsAntialias = true, Color = theme.AccentViolet };
        using var valEmerald = new SKPaint { IsAntialias = true, Color = theme.AccentEmerald };

        canvas.DrawText("MOMENTARY LUFS", rx, 24, lblFont, muted);
        canvas.DrawText($"{tel.MomentaryLufs:F1} LUFS", rx, 41, valFont, valCyan);

        canvas.DrawText("TRUE PEAK (4x)", rx, 62, lblFont, muted);
        canvas.DrawText($"{tel.TruePeakDbTp:F1} dBTP", rx, 79, valFont, valViolet);

        canvas.DrawText($"PHASE CORR: {tel.PhaseCorrelation:+0.00;-0.00}", rx, 100, lblFont, valEmerald);
    }
}
