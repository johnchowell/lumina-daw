namespace LuminaDaw.Core.Controllers;

/// <summary>Abstract base controller providing unified state notifications and lifecycle disposal.</summary>
public abstract class BaseController : IDisposable
{
    protected readonly object SyncRoot = new();
    public event Action? StateChanged;

    protected void RaiseStateChanged() => StateChanged?.Invoke();

    public virtual void Dispose() { }
}
