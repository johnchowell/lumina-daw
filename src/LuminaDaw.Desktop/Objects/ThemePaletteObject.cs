using LuminaDaw.Core.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Objects;

public enum VisualEffectsTier
{
    Ultra,
    Balanced,
    ReducedMotion
}

public sealed record StudioFontProfile(
    string ProfileName,
    string UiFontFamily,
    string MonoFontFamily,
    SKFontStyleWeight UiWeight = SKFontStyleWeight.Light,
    SKFontStyleWeight MonoWeight = SKFontStyleWeight.Light,
    float LetterSpacing = 0.75f);

/// <summary>Sharp hardware studio palette and slim tracked typography configuration in Electric Blue, Hot Pink, and Laser Yellow.</summary>
public sealed class ThemePaletteObject : DomainObject
{
    public static readonly StudioFontProfile[] BuiltInFontProfiles =
    [
        new("Roboto Slim", "Roboto Condensed", "IBM Plex Mono", SKFontStyleWeight.Light, SKFontStyleWeight.Light, 0.80f),
        new("Roboto Light", "Roboto", "IBM Plex Mono", SKFontStyleWeight.Light, SKFontStyleWeight.Light, 0.65f),
        new("Plex Cond", "IBM Plex Sans Condensed", "IBM Plex Mono", SKFontStyleWeight.Light, SKFontStyleWeight.Light, 0.60f),
        new("Plex Mono", "IBM Plex Mono", "IBM Plex Mono", SKFontStyleWeight.Light, SKFontStyleWeight.Light, 0.45f),
        new("Adventor", "TeX Gyre Adventor", "IBM Plex Mono", SKFontStyleWeight.Normal, SKFontStyleWeight.Light, 0.55f)
    ];

    public VisualEffectsTier EffectsTier { get; set; } = VisualEffectsTier.Ultra;
    public float BloomIntensity { get; set; } = 1.0f;
    public float GlassOpacity { get; set; } = 0.84f;
    public float CornerRadius { get; set; } = 2.0f;

    public string FontProfileName { get; private set; } = "Roboto Slim";
    public string UiFontFamily { get; private set; } = "Roboto Condensed";
    public string MonoFontFamily { get; private set; } = "IBM Plex Mono";
    public float LetterSpacing { get; private set; } = 0.80f;
    public bool IsLightWeight { get; private set; } = true;
    public SKTypeface UiTypeface { get; private set; } = SKTypeface.Default;
    public SKTypeface MonoTypeface { get; private set; } = SKTypeface.Default;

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

    public ThemePaletteObject()
    {
        Name = "Lumina Precision Blue-Pink-Yellow";
        SetFontProfile("Roboto Slim");
    }

    public void SetFontProfile(string profileName)
    {
        var prof = BuiltInFontProfiles.FirstOrDefault(p => p.ProfileName.Equals(profileName, StringComparison.OrdinalIgnoreCase))
                   ?? BuiltInFontProfiles[0];
        FontProfileName = prof.ProfileName;
        UiFontFamily = prof.UiFontFamily;
        MonoFontFamily = prof.MonoFontFamily;
        LetterSpacing = prof.LetterSpacing;
        IsLightWeight = prof.UiWeight <= SKFontStyleWeight.Light;

        UiTypeface = SKTypeface.FromFamilyName(UiFontFamily, prof.UiWeight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                     ?? SKTypeface.FromFamilyName(UiFontFamily)
                     ?? SKTypeface.Default;
        MonoTypeface = SKTypeface.FromFamilyName(MonoFontFamily, prof.MonoWeight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                       ?? SKTypeface.FromFamilyName(MonoFontFamily)
                       ?? UiTypeface;
    }

    public string CycleFontProfile()
    {
        int idx = Array.FindIndex(BuiltInFontProfiles, p => p.ProfileName == FontProfileName);
        var next = BuiltInFontProfiles[(idx + 1) % BuiltInFontProfiles.Length];
        SetFontProfile(next.ProfileName);
        return next.ProfileName;
    }
}
