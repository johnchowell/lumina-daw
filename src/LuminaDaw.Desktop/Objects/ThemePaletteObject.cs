using Avalonia.Platform;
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
    string AvaloniaFamilyName,
    string TtfFileName,
    string MonoFamilyName,
    string MonoTtfFileName,
    float LetterSpacing = 0.55f);

/// <summary>Sharp hardware studio palette and cross-platform embedded font registry in Blue, Pink, and Yellow.</summary>
public sealed class ThemePaletteObject : DomainObject
{
    private const string FontAssetRoot = "avares://LuminaDaw.Desktop/Assets/Fonts";
    private static readonly Dictionary<string, SKTypeface> TypefaceCache = new(StringComparer.OrdinalIgnoreCase);

    public static readonly StudioFontProfile[] BuiltInFontProfiles =
    [
        new("Barlow Semi", "Barlow Semi Condensed", "BarlowSemiCondensed-Regular.ttf", "JetBrains Mono", "JetBrainsMono-Regular.ttf", 0.55f),
        new("Barlow", "Barlow", "Barlow-Regular.ttf", "JetBrains Mono", "JetBrainsMono-Regular.ttf", 0.45f),
        new("Saira Semi", "Saira SemiCondensed", "SairaSemiCondensed-Regular.ttf", "JetBrains Mono", "JetBrainsMono-Regular.ttf", 0.60f),
        new("Space Grotesk", "Space Grotesk", "SpaceGrotesk-Regular.ttf", "JetBrains Mono", "JetBrainsMono-Regular.ttf", 0.35f),
        new("Lato", "Lato", "Lato-Regular.ttf", "JetBrains Mono", "JetBrainsMono-Regular.ttf", 0.45f)
    ];

    public VisualEffectsTier EffectsTier { get; set; } = VisualEffectsTier.Ultra;
    public float BloomIntensity { get; set; } = 1.0f;
    public float GlassOpacity { get; set; } = 0.84f;
    public float CornerRadius { get; set; } = 2.0f;

    public string FontProfileName { get; private set; } = "Barlow Semi";
    public string UiFontFamily { get; private set; } = "Barlow Semi Condensed";
    public string MonoFontFamily { get; private set; } = "JetBrains Mono";
    public string UiAvaloniaFontUri { get; private set; } = $"{FontAssetRoot}#Barlow Semi Condensed";
    public string MonoAvaloniaFontUri { get; private set; } = $"{FontAssetRoot}#JetBrains Mono";
    public float LetterSpacing { get; private set; } = 0.55f;
    public bool IsLightWeight => false;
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
        SetFontProfile("Barlow Semi");
    }

    public void SetFontProfile(string profileName)
    {
        var prof = BuiltInFontProfiles.FirstOrDefault(p => p.ProfileName.Equals(profileName, StringComparison.OrdinalIgnoreCase))
                   ?? BuiltInFontProfiles[0];
        FontProfileName = prof.ProfileName;
        UiFontFamily = prof.AvaloniaFamilyName;
        MonoFontFamily = prof.MonoFamilyName;
        UiAvaloniaFontUri = $"{FontAssetRoot}#{prof.AvaloniaFamilyName}";
        MonoAvaloniaFontUri = $"{FontAssetRoot}#{prof.MonoFamilyName}";
        LetterSpacing = prof.LetterSpacing;

        UiTypeface = LoadEmbeddedTypeface(prof.TtfFileName, prof.AvaloniaFamilyName);
        MonoTypeface = LoadEmbeddedTypeface(prof.MonoTtfFileName, prof.MonoFamilyName);
    }

    public string CycleFontProfile()
    {
        int idx = Array.FindIndex(BuiltInFontProfiles, p => p.ProfileName == FontProfileName);
        var next = BuiltInFontProfiles[(idx + 1) % BuiltInFontProfiles.Length];
        SetFontProfile(next.ProfileName);
        return next.ProfileName;
    }

    private static SKTypeface LoadEmbeddedTypeface(string fileName, string fallbackFamily)
    {
        if (TypefaceCache.TryGetValue(fileName, out var cached)) return cached;
        try
        {
            var uri = new Uri($"{FontAssetRoot}/{fileName}");
            if (AssetLoader.Exists(uri))
            {
                using var stream = AssetLoader.Open(uri);
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;
                var loaded = SKTypeface.FromStream(ms);
                if (loaded is not null)
                {
                    TypefaceCache[fileName] = loaded;
                    return loaded;
                }
            }
        }
        catch { }

        return SKTypeface.FromFamilyName(fallbackFamily) ?? SKTypeface.Default;
    }
}
