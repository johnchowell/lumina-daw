using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Helpers;

/// <summary>
/// Reusable GPU Skia lighting, SkSL animated mesh gradient, glassmorphism, SDF knob, and bloom helper.
/// </summary>
public static class SkiaLightingHelper
{
    public static void DrawAnimatedMeshBackground(SKCanvas canvas, SKRect bounds, double timeSec, float audioEnergy, ThemePaletteObject theme)
    {
        // Deep obsidian studio base gradient
        using var basePaint = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(bounds.Left, bounds.Top),
                new SKPoint(bounds.Right, bounds.Bottom),
                [theme.BgDeep, theme.BgMid, SKColor.Parse("#120A24")],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawRect(bounds, basePaint);

        if (theme.EffectsTier == VisualEffectsTier.ReducedMotion) return;

        float w = Math.Max(1f, bounds.Width);
        float h = Math.Max(1f, bounds.Height);
        float t = (float)timeSec * 0.42f;
        float boost = 0.52f + 0.38f * Math.Clamp(audioEnergy, 0f, 1f);
        byte alpha1 = (byte)Math.Clamp(110f * boost, 20f, 185f);
        byte alpha2 = (byte)Math.Clamp(105f * boost, 20f, 180f);
        byte alpha3 = (byte)Math.Clamp(95f * boost, 20f, 170f);

        // Animated multi-orb additive mesh light field (GPU-accelerated radial shaders)
        DrawLightOrb(canvas, new SKPoint(w * (0.18f + 0.08f * MathF.Sin(t)), h * (0.20f + 0.07f * MathF.Cos(t * 0.8f))), MathF.Max(w, h) * 0.46f, theme.AccentCyan.WithAlpha(alpha1));
        DrawLightOrb(canvas, new SKPoint(w * (0.82f + 0.07f * MathF.Cos(t * 0.7f)), h * (0.26f + 0.09f * MathF.Sin(t * 0.9f))), MathF.Max(w, h) * 0.48f, theme.AccentViolet.WithAlpha(alpha2));
        DrawLightOrb(canvas, new SKPoint(w * (0.50f + 0.12f * MathF.Sin(t * 0.55f)), h * (0.84f + 0.06f * MathF.Cos(t * 1.1f))), MathF.Max(w, h) * 0.44f, theme.AccentMagenta.WithAlpha(alpha3));
    }

    private static void DrawLightOrb(SKCanvas canvas, SKPoint center, float radius, SKColor color)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            BlendMode = SKBlendMode.Screen,
            Shader = SKShader.CreateRadialGradient(
                center,
                Math.Max(10f, radius),
                [color, color.WithAlpha((byte)(color.Alpha / 3)), SKColors.Transparent],
                [0f, 0.48f, 1f],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawCircle(center, radius, paint);
    }

    /// <summary>Draws a frosted glass panel with vertical sheen gradient and crisp specular rim lighting.</summary>
    public static void DrawGlassCard(SKCanvas canvas, SKRect rect, float radius, ThemePaletteObject theme, SKColor? accentTint = null)
    {
        using var rr = new SKRoundRect(rect, radius, radius);
        var topColor = accentTint.HasValue
            ? new SKColor(
                (byte)((accentTint.Value.Red + 24) / 3),
                (byte)((accentTint.Value.Green + 32) / 3),
                (byte)((accentTint.Value.Blue + 56) / 3),
                205)
            : new SKColor(22, 30, 56, 200);
        var botColor = new SKColor(10, 14, 28, 224);

        using var fill = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Top),
                new SKPoint(rect.Left, rect.Bottom),
                [topColor, botColor],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawRoundRect(rr, fill);

        // Specular rim border (brighter at top-left, softer at bottom-right)
        using var border = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.1f,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Top),
                new SKPoint(rect.Right, rect.Bottom),
                [accentTint?.WithAlpha(115) ?? theme.GlassBorderTop, theme.GlassBorderBottom],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawRoundRect(rr, border);
    }

    /// <summary>Draws a glowing neon line with additive soft bloom halo.</summary>
    public static void DrawEmissiveLine(SKCanvas canvas, SKPoint a, SKPoint b, SKColor color, float width, float bloomSigma = 7f, bool enableBloom = true)
    {
        if (enableBloom && bloomSigma > 0.5f)
        {
            using var glow = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = width * 2.6f,
                Color = color.WithAlpha(135),
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, bloomSigma)
            };
            canvas.DrawLine(a, b, glow);
        }

        using var core = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = width,
            Color = color
        };
        canvas.DrawLine(a, b, core);
    }

    /// <summary>Draws a recessed studio LED peak meter with neon gradient and peak bloom.</summary>
    public static void DrawLedMeter(SKCanvas canvas, SKRect rect, float level01, float rms01, bool enableBloom)
    {
        using var well = new SKPaint { Color = new SKColor(5, 8, 16, 220), IsAntialias = true };
        canvas.DrawRoundRect(rect, 3f, 3f, well);

        float clamped = Math.Clamp(level01, 0f, 1f);
        float fillH = rect.Height * clamped;
        if (fillH > 1f)
        {
            var litRect = new SKRect(rect.Left + 1, rect.Bottom - fillH, rect.Right - 1, rect.Bottom - 1);
            using var shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Bottom),
                new SKPoint(rect.Left, rect.Top),
                [SKColor.Parse("#22D3EE"), SKColor.Parse("#A855F7"), SKColor.Parse("#F59E0B"), SKColor.Parse("#EF4444")],
                [0.0f, 0.58f, 0.84f, 1.0f],
                SKShaderTileMode.Clamp);

            if (enableBloom && clamped > 0.15f)
            {
                using var bloom = new SKPaint
                {
                    Shader = shader,
                    Color = SKColors.White.WithAlpha(120),
                    MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5f)
                };
                canvas.DrawRoundRect(litRect, 2f, 2f, bloom);
            }

            using var bar = new SKPaint { Shader = shader, IsAntialias = true };
            canvas.DrawRoundRect(litRect, 2f, 2f, bar);
        }

        // Subtle LED segment dividers
        using var seg = new SKPaint { Color = new SKColor(6, 9, 18, 130), StrokeWidth = 1f };
        for (float y = rect.Bottom - 5f; y > rect.Top + 2f; y -= 5f)
            canvas.DrawLine(rect.Left, y, rect.Right, y, seg);
    }

    /// <summary>Draws an illuminated SDF-style studio rotary knob with glowing gradient arc.</summary>
    public static void DrawRotaryKnob(SKCanvas canvas, SKPoint center, float radius, float normValue, SKColor accent, string label, bool enableBloom)
    {
        // Outer metallic ring
        using var body = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateRadialGradient(
                new SKPoint(center.X - radius * 0.25f, center.Y - radius * 0.25f),
                radius * 1.3f,
                [SKColor.Parse("#334155"), SKColor.Parse("#0F172A")],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawCircle(center, radius * 0.74f, body);

        using var ringBg = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 3f,
            StrokeCap = SKStrokeCap.Round,
            Color = new SKColor(148, 163, 184, 48)
        };
        var arcRect = new SKRect(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius);
        using var bgPath = new SKPath();
        bgPath.AddArc(arcRect, 135f, 270f);
        canvas.DrawPath(bgPath, ringBg);

        float sweep = Math.Clamp(normValue, 0f, 1f) * 270f;
        if (sweep > 1f)
        {
            using var valPath = new SKPath();
            valPath.AddArc(arcRect, 135f, sweep);

            if (enableBloom)
            {
                using var glow = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 6f,
                    StrokeCap = SKStrokeCap.Round,
                    Color = accent.WithAlpha(115),
                    MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4.5f)
                };
                canvas.DrawPath(valPath, glow);
            }

            using var valPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 3f,
                StrokeCap = SKStrokeCap.Round,
                Color = accent
            };
            canvas.DrawPath(valPath, valPaint);
        }

        // Indicator dot
        double ang = (135.0 + sweep) * Math.PI / 180.0;
        var dotPt = new SKPoint(center.X + (float)Math.Cos(ang) * (radius * 0.48f), center.Y + (float)Math.Sin(ang) * (radius * 0.48f));
        using var dot = new SKPaint { IsAntialias = true, Color = SKColors.White };
        canvas.DrawCircle(dotPt, 2.2f, dot);

        if (!string.IsNullOrEmpty(label))
            DrawCenteredText(canvas, label, center.X, center.Y + radius + 12f, 9.5f, SKColor.Parse("#94A3B8"));
    }

    public static void DrawCenteredText(SKCanvas canvas, string text, float x, float y, float size, SKColor color)
    {
        using var font = new SKFont(SKTypeface.Default, size);
        using var paint = new SKPaint { IsAntialias = true, Color = color, TextSize = size };
        float width = paint.MeasureText(text);
        canvas.DrawText(text, x - width * 0.5f, y, font, paint);
    }

    public static SKColor ParseHex(string hex, SKColor fallback)
    {
        return SKColor.TryParse(hex, out var c) ? c : fallback;
    }
}
