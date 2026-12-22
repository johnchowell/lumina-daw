using LuminaDaw.Core.Objects;

namespace LuminaDaw.Desktop.Objects;

/// <summary>Normalized layout bounds for one movable and resizable studio subsection.</summary>
public sealed class StudioModuleObject : DomainObject
{
    public string ModuleId { get; set; } = string.Empty;
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 0.25;
    public double Height { get; set; } = 0.50;
    public int ZIndex { get; set; }

    public StudioModuleObject CloneModule() => new()
    {
        Id = Id,
        ModuleId = ModuleId,
        Name = Name,
        ColorHex = ColorHex,
        X = X,
        Y = Y,
        Width = Width,
        Height = Height,
        ZIndex = ZIndex
    };
}

/// <summary>Named, savable studio workspace layout containing positions and sizes of all modular subsections.</summary>
public sealed class StudioLayoutObject : DomainObject
{
    public bool IsBuiltIn { get; set; }
    public string PreferredTab { get; set; } = "Timeline";
    public List<StudioModuleObject> Modules { get; set; } = new();

    public StudioLayoutObject CloneLayout(string? newName = null, bool isBuiltIn = false) => new()
    {
        Name = newName ?? Name,
        IsBuiltIn = isBuiltIn,
        PreferredTab = PreferredTab,
        Modules = Modules.Select(m => m.CloneModule()).ToList()
    };
}
