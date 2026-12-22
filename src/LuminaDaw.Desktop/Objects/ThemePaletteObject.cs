using LuminaDaw.Core.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Objects;

public enum VisualEffectsTier
{
    Ultra,
    Balanced,
    ReducedMotion
}

/// <summary>Theme palette, animated gradient stops, and lighting configuration.</summary>
public sealed class ThemePaletteObject : DomainObject
{
    public VisualEffectsTier EffectsTier { get; set; } = VisualEffectsTier.Ultra;
    public float BloomIntensity { get; set; } = 1.0f;
    public float GlassOpacity { get; set; } = 0.72f;

    public SKColor BgDeep { get; set; } = SKColor.Parse("#060812");
    public SKColor BgMid { get; set; } = SKColor.Parse("#0D1226");
    public SKColor GlassFill { get; set; } = new(16, 22, 42, 188);
    public SKColor GlassBorderTop { get; set; } = new(255, 255, 255, 42);
    public SKColor GlassBorderBottom { get; set; } = new(120, 170, 255, 18);

    public SKColor AccentCyan { get; set; } = SKColor.Parse("#22D3EE");
    public SKColor AccentViolet { get; set; } = SKColor.Parse("#A855F7");
    public SKColor AccentMagenta { get; set; } = SKColor.Parse("#F472B6");
    public SKColor AccentAmber { get; set; } = SKColor.Parse("#F59E0B");
    public SKColor AccentCrimson { get; set; } = SKColor.Parse("#EF4444");
    public SKColor AccentEmerald { get; set; } = SKColor.Parse("#2DD4BF");

    public SKColor TextPrimary { get; set; } = SKColor.Parse("#F1F5F9");
    public SKColor TextMuted { get; set; } = SKColor.Parse("#94A3B8");
    public SKColor GridMajor { get; set; } = new(148, 163, 184, 40);
    public SKColor GridMinor { get; set; } = new(148, 163, 184, 16);

    public ThemePaletteObject() => Name = "Lumina Obsidian Neon";
}
