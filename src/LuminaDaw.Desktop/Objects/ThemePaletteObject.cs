using LuminaDaw.Core.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Objects;

public enum VisualEffectsTier
{
    Ultra,
    Balanced,
    ReducedMotion
}

/// <summary>Sharp hardware studio palette in Electric Blue, Hot Pink, and Laser Yellow.</summary>
public sealed class ThemePaletteObject : DomainObject
{
    public VisualEffectsTier EffectsTier { get; set; } = VisualEffectsTier.Ultra;
    public float BloomIntensity { get; set; } = 1.0f;
    public float GlassOpacity { get; set; } = 0.84f;
    public float CornerRadius { get; set; } = 2.5f;

    public SKColor BgDeep { get; set; } = SKColor.Parse("#050814");
    public SKColor BgMid { get; set; } = SKColor.Parse("#0A1124");
    public SKColor ChassisPanel { get; set; } = new(11, 17, 34, 224);
    public SKColor RecessedWell { get; set; } = new(4, 7, 15, 240);
    public SKColor GlassBorderTop { get; set; } = new(56, 189, 248, 72);
    public SKColor GlassBorderBottom { get; set; } = new(255, 46, 151, 34);

    // Core Blue / Pink / Yellow Neon Trio
    public SKColor AccentBlue { get; set; } = SKColor.Parse("#00B4FF");
    public SKColor AccentElectricBlue { get; set; } = SKColor.Parse("#2563EB");
    public SKColor AccentPink { get; set; } = SKColor.Parse("#FF2E97");
    public SKColor AccentYellow { get; set; } = SKColor.Parse("#FFD60A");
    public SKColor AccentDanger { get; set; } = SKColor.Parse("#FF2E63");

    public SKColor TextPrimary { get; set; } = SKColor.Parse("#F1F5F9");
    public SKColor TextMuted { get; set; } = SKColor.Parse("#8EA2C2");
    public SKColor GridMajor { get; set; } = new(56, 189, 248, 38);
    public SKColor GridMinor { get; set; } = new(148, 163, 184, 15);

    public ThemePaletteObject() => Name = "Lumina Precision Blue-Pink-Yellow";
}
