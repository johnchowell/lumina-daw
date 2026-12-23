using LuminaDaw.Core.Controllers;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;

namespace LuminaDaw.Desktop.Controllers;

/// <summary>
/// Manages modular panel geometry, magnetic edge snapping, Z-order focus, and SiQL-persisted studio layouts.
/// </summary>
public sealed class LayoutController : BaseController
{
    private readonly LayoutStorageHelper _storage;
    private int _topZ = 10;

    public List<StudioLayoutObject> Layouts { get; private set; }
    public StudioLayoutObject ActiveLayout { get; private set; }

    public LayoutController(string databaseFolder)
    {
        _storage = new LayoutStorageHelper(databaseFolder);
        Layouts = _storage.LoadAllLayouts();
        ActiveLayout = Layouts[0].CloneLayout(Layouts[0].Name, Layouts[0].IsBuiltIn);
    }

    public IReadOnlyList<string> GetLayoutNames() => Layouts.Select(l => l.Name).ToList();

    public StudioModuleObject? GetModule(string moduleId) =>
        ActiveLayout.Modules.FirstOrDefault(m => m.ModuleId.Equals(moduleId, StringComparison.OrdinalIgnoreCase));

    public bool SwitchLayout(string layoutName)
    {
        var found = Layouts.FirstOrDefault(l => l.Name.Equals(layoutName, StringComparison.OrdinalIgnoreCase));
        if (found is null) return false;
        ActiveLayout = found.CloneLayout(found.Name, found.IsBuiltIn);
        RaiseStateChanged();
        return true;
    }

    public StudioLayoutObject SaveCurrentLayout(string name, string activeTabName)
    {
        string clean = string.IsNullOrWhiteSpace(name) ? $"Custom {Layouts.Count + 1}" : name.Trim();
        var saved = ActiveLayout.CloneLayout(clean, isBuiltIn: false);
        saved.PreferredTab = activeTabName;

        _storage.SaveLayout(saved);
        int idx = Layouts.FindIndex(l => l.Name.Equals(clean, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) Layouts[idx] = saved;
        else Layouts.Add(saved);

        ActiveLayout = saved.CloneLayout(saved.Name, false);
        RaiseStateChanged();
        return saved;
    }

    public void ResetActiveLayout()
    {
        var builtIn = LayoutStorageHelper.CreateBuiltInPresets()
            .FirstOrDefault(l => l.Name.Equals(ActiveLayout.Name, StringComparison.OrdinalIgnoreCase))
            ?? LayoutStorageHelper.CreateBuiltInPresets()[0];
        ActiveLayout = builtIn.CloneLayout(builtIn.Name, builtIn.IsBuiltIn);
        RaiseStateChanged();
    }

    public void ToggleModuleVisibility(string moduleId)
    {
        var mod = GetModule(moduleId);
        if (mod is null) return;
        if (mod.Width > 0.01 && mod.Height > 0.01)
        {
            mod.Width = 0.0;
            mod.Height = 0.0;
        }
        else
        {
            var def = LayoutStorageHelper.CreateBuiltInPresets()[0].Modules
                .FirstOrDefault(m => m.ModuleId.Equals(moduleId, StringComparison.OrdinalIgnoreCase));
            mod.X = def?.X ?? 0.05;
            mod.Y = def?.Y ?? 0.05;
            mod.Width = def?.Width ?? 0.22;
            mod.Height = def?.Height ?? 0.55;
            mod.ZIndex = ++_topZ;
        }
        RaiseStateChanged();
    }

    public void BringToFront(string moduleId)
    {
        var mod = GetModule(moduleId);
        if (mod is null) return;
        mod.ZIndex = ++_topZ;
        RaiseStateChanged();
    }

    /// <summary>Updates module position/size in normalized coordinates with magnetic edge snapping.</summary>
    public void UpdateModuleBounds(string moduleId, double x, double y, double w, double h, double snapThreshold = 0.012)
    {
        var mod = GetModule(moduleId);
        if (mod is null) return;

        const double minW = 0.11;
        const double minH = 0.11;
        w = Math.Clamp(w, minW, 1.0);
        h = Math.Clamp(h, minH, 1.0);
        x = Math.Clamp(x, 0.0, 1.0 - w);
        y = Math.Clamp(y, 0.0, 1.0 - h);

        // Snap to outer canvas borders
        if (Math.Abs(x) < snapThreshold) x = 0.0;
        if (Math.Abs(y) < snapThreshold) y = 0.0;
        if (Math.Abs((x + w) - 1.0) < snapThreshold) x = 1.0 - w;
        if (Math.Abs((y + h) - 1.0) < snapThreshold) y = 1.0 - h;

        // Magnetic snap to sibling module edges
        foreach (var other in ActiveLayout.Modules)
        {
            if (other.ModuleId == moduleId || other.Width <= 0.01 || other.Height <= 0.01) continue;
            if (Math.Abs(x - (other.X + other.Width)) < snapThreshold) x = other.X + other.Width;
            if (Math.Abs((x + w) - other.X) < snapThreshold) x = other.X - w;
            if (Math.Abs(y - (other.Y + other.Height)) < snapThreshold) y = other.Y + other.Height;
            if (Math.Abs((y + h) - other.Y) < snapThreshold) y = other.Y - h;
        }

        mod.X = Math.Clamp(x, 0.0, 1.0 - w);
        mod.Y = Math.Clamp(y, 0.0, 1.0 - h);
        mod.Width = w;
        mod.Height = h;
        RaiseStateChanged();
    }

    public override void Dispose() => _storage.Dispose();
}
