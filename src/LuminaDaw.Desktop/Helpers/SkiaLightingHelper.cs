using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Helpers;

/// <summary>
/// Reusable GPU Skia lighting, Blue/Pink/Yellow ambient gradient, machined bevel panel, SDF knob, and bloom helper.
/// </summary>
public static class SkiaLightingHelper
{
    public static void DrawAnimatedMeshBackground(SKCanvas canvas, SKRect bounds, double timeSec, float audioEnergy, ThemePaletteObject theme)
    {
        using var basePaint = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(bounds.Left, bounds.Top),
                new SKPoint(bounds.Right, bounds.Bottom),
                [theme.BgDeep, theme.BgMid, SKColor.Parse("#14081A")],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawRect(bounds, basePaint);

        if (theme.EffectsTier == VisualEffectsTier.ReducedMotion) return;

        float w = Math.Max(1f, bounds.Width);
        float h = Math.Max(1f, bounds.Height);
        float t = (float)timeSec * 0.42f;
        float boost = 0.50f + 0.40f * Math.Clamp(audioEnergy, 0f, 1f);

        byte alphaBlue = (byte)Math.Clamp(48f * boost, 10f, 82f);
        byte alphaPink = (byte)Math.Clamp(40f * boost, 8f, 70f);
        byte alphaYellow = (byte)Math.Clamp(26f * boost, 6f, 48f);

        // Subtle Blue / Pink / Yellow studio ambient wash
        DrawLightOrb(canvas, new SKPoint(w * (0.16f + 0.08f * MathF.Sin(t)), h * (0.18f + 0.06f * MathF.Cos(t * 0.8f))), MathF.Max(w, h) * 0.42f, theme.AccentBlue.WithAlpha(alphaBlue));
        DrawLightOrb(canvas, new SKPoint(w * (0.84f + 0.07f * MathF.Cos(t * 0.7f)), h * (0.28f + 0.08f * MathF.Sin(t * 0.9f))), MathF.Max(w, h) * 0.40f, theme.AccentPink.WithAlpha(alphaPink));
        DrawLightOrb(canvas, new SKPoint(w * (0.50f + 0.14f * MathF.Sin(t * 0.55f)), h * (0.88f + 0.05f * MathF.Cos(t * 1.1f))), MathF.Max(w, h) * 0.34f, theme.AccentYellow.WithAlpha(alphaYellow));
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
                [0f, 0.46f, 1f],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawCircle(center, radius, paint);
    }

    /// <summary>Draws a sharp-cornered machined glass/metal studio panel with directional specular edge lighting.</summary>
    public static void DrawGlassCard(SKCanvas canvas, SKRect rect, float radius, ThemePaletteObject theme, SKColor? accentTint = null)
    {
        float r = Math.Min(radius, 3f);
        using var rr = new SKRoundRect(rect, r, r);

        var topColor = accentTint.HasValue
            ? new SKColor(
                (byte)((accentTint.Value.Red + 18) / 4),
                (byte)((accentTint.Value.Green + 28) / 4),
                (byte)((accentTint.Value.Blue + 56) / 4),
                220)
            : new SKColor(16, 23, 44, 224);
        var botColor = new SKColor(7, 10, 22, 238);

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

        // Subtle 1px single-hue top specular edge
        SKColor rimAccent = accentTint ?? theme.AccentBlue;
        using var topSpecular = new SKPaint
        {
            IsAntialias = true,
            StrokeWidth = 1f,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Top),
                new SKPoint(rect.Right, rect.Top),
                [rimAccent.WithAlpha(115), rimAccent.WithAlpha(24)],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawLine(rect.Left + r, rect.Top + 0.5f, rect.Right - r, rect.Top + 0.5f, topSpecular);

        using var border = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.0f,
            Color = accentTint?.WithAlpha(135) ?? new SKColor(148, 163, 184, 38)
        };
        canvas.DrawRoundRect(rr, border);
    }

    /// <summary>Draws a glowing neon beam with additive soft bloom halo.</summary>
    public static void DrawEmissiveLine(SKCanvas canvas, SKPoint a, SKPoint b, SKColor color, float width, float bloomSigma = 6.5f, bool enableBloom = true)
    {
        if (enableBloom && bloomSigma > 0.5f)
        {
            using var glow = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = width * 2.5f,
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

    /// <summary>Draws a sharp recessed studio LED peak meter scaled in calibrated dBFS (-60 to 0 dB).</summary>
    public static void DrawLedMeter(SKCanvas canvas, SKRect rect, float levelLinear, float rmsLinear, bool enableBloom)
    {
        using var well = new SKPaint { Color = new SKColor(4, 7, 15, 240), IsAntialias = true };
        canvas.DrawRoundRect(rect, 1.5f, 1.5f, well);

        // Calibrated dBFS mapping (-60 dB -> 0.0, 0 dB -> 1.0)
        float db = levelLinear <= 1e-6f ? -60f : 20f * MathF.Log10(levelLinear);
        float clamped = Math.Clamp((db + 60f) / 60f, 0f, 1f);
        float fillH = rect.Height * clamped;
        if (fillH > 1f)
        {
            var litRect = new SKRect(rect.Left + 1, rect.Bottom - fillH, rect.Right - 1, rect.Bottom - 1);
            SKColor topCol = db >= -1.0f ? SKColor.Parse("#FF2E97") : db >= -6.0f ? SKColor.Parse("#FFD60A") : SKColor.Parse("#38BDF8");
            using var shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Bottom),
                new SKPoint(rect.Left, rect.Top),
                [SKColor.Parse("#0369A1"), SKColor.Parse("#00B4FF"), topCol],
                [0.0f, 0.72f, 1.0f],
                SKShaderTileMode.Clamp);

            if (enableBloom && clamped > 0.14f)
            {
                using var bloom = new SKPaint
                {
                    Shader = shader,
                    Color = SKColors.White.WithAlpha(110),
                    MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3.5f)
                };
                canvas.DrawRect(litRect, bloom);
            }

            using var bar = new SKPaint { Shader = shader, IsAntialias = true };
            canvas.DrawRect(litRect, bar);
        }

        // Crisp LED segment ticks
        using var seg = new SKPaint { Color = new SKColor(4, 7, 14, 155), StrokeWidth = 1f };
        for (float y = rect.Bottom - 4f; y > rect.Top + 2f; y -= 4f)
            canvas.DrawLine(rect.Left, y, rect.Right, y, seg);
    }

    /// <summary>Draws a machined studio rotary encoder with neon arc and indicator line.</summary>
    public static void DrawRotaryKnob(SKCanvas canvas, SKPoint center, float radius, float normValue, SKColor accent, string label, bool enableBloom, SKTypeface? typeface = null, float tracking = 0.65f)
    {
        using var body = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(center.X - radius, center.Y - radius),
                new SKPoint(center.X + radius, center.Y + radius),
                [SKColor.Parse("#2B3856"), SKColor.Parse("#0C1222")],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawCircle(center, radius * 0.72f, body);

        using var bevel = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = new SKColor(255, 255, 255, 45) };
        canvas.DrawCircle(center, radius * 0.72f, bevel);

        using var ringBg = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            StrokeCap = SKStrokeCap.Butt,
            Color = new SKColor(148, 163, 184, 42)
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
                    StrokeWidth = 3.2f,
                    Color = accent.WithAlpha(95),
                    MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f)
                };
                canvas.DrawPath(valPath, glow);
            }

            using var valPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.5f,
                Color = accent
            };
            canvas.DrawPath(valPath, valPaint);
        }

        double ang = (135.0 + sweep) * Math.PI / 180.0;
        var p0 = new SKPoint(center.X + (float)Math.Cos(ang) * (radius * 0.22f), center.Y + (float)Math.Sin(ang) * (radius * 0.22f));
        var p1 = new SKPoint(center.X + (float)Math.Cos(ang) * (radius * 0.62f), center.Y + (float)Math.Sin(ang) * (radius * 0.62f));
        using var tick = new SKPaint { IsAntialias = true, StrokeWidth = 1.2f, Color = SKColors.White };
        canvas.DrawLine(p0, p1, tick);

        if (!string.IsNullOrEmpty(label))
            DrawCenteredText(canvas, label, center.X, center.Y + radius + 11f, 9f, SKColor.Parse("#8EA2C2"), typeface, tracking);
    }

    public static void DrawTrackedText(SKCanvas canvas, string text, float x, float y, float size, SKColor color, SKTypeface? typeface = null, float tracking = 0.7f, bool alignRight = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        var tf = typeface ?? SKTypeface.Default;
        using var font = new SKFont(tf, size) { Subpixel = true };
        using var paint = new SKPaint { IsAntialias = true, Color = color, TextSize = size, Typeface = tf };

        if (tracking <= 0.05f)
        {
            float drawX = alignRight ? x - paint.MeasureText(text) : x;
            canvas.DrawText(text, drawX, y, font, paint);
            return;
        }

        float totalW = MeasureTrackedWidth(paint, text, tracking);
        float cursor = alignRight ? x - totalW : x;
        for (int i = 0; i < text.Length; i++)
        {
            string ch = text.Substring(i, 1);
            canvas.DrawText(ch, cursor, y, font, paint);
            cursor += paint.MeasureText(ch) + tracking;
        }
    }

    public static void DrawCenteredText(SKCanvas canvas, string text, float x, float y, float size, SKColor color, SKTypeface? typeface = null, float tracking = 0.7f)
    {
        if (string.IsNullOrEmpty(text)) return;
        var tf = typeface ?? SKTypeface.Default;
        using var paint = new SKPaint { IsAntialias = true, Color = color, TextSize = size, Typeface = tf };
        float width = tracking <= 0.05f ? paint.MeasureText(text) : MeasureTrackedWidth(paint, text, tracking);
        DrawTrackedText(canvas, text, x - width * 0.5f, y, size, color, tf, tracking);
    }

    private static float MeasureTrackedWidth(SKPaint paint, string text, float tracking)
    {
        float w = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            w += paint.MeasureText(text.Substring(i, 1));
            if (i < text.Length - 1) w += tracking;
        }
        return w;
    }

    public static string TruncateWithEllipsis(string text, float maxWidth, float size, SKTypeface? typeface = null, float tracking = 0.45f)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 12f) return text;
        var tf = typeface ?? SKTypeface.Default;
        using var paint = new SKPaint { IsAntialias = true, TextSize = size, Typeface = tf };
        if (MeasureTrackedWidth(paint, text, tracking) <= maxWidth) return text;

        const string ell = "…";
        for (int len = text.Length - 1; len > 1; len--)
        {
            string candidate = text[..len].TrimEnd() + ell;
            if (MeasureTrackedWidth(paint, candidate, tracking) <= maxWidth) return candidate;
        }
        return text[..1] + ell;
    }

    public static SKColor ParseHex(string hex, SKColor fallback) =>
        SKColor.TryParse(hex, out var c) ? c : fallback;
}
