using System.Text.Json;

namespace LuminaDaw.Core.Objects;

/// <summary>
/// Base class for all domain entities in LuminaDAW.
/// Provides identity, metadata, color styling, and deep cloning.
/// </summary>
public abstract class DomainObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "Untitled";
    public string ColorHex { get; set; } = "#38BDF8";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;

    public void Touch() => ModifiedUtc = DateTime.UtcNow;

    public virtual string ToJson() => JsonSerializer.Serialize(this, GetType(), SharedJsonOptions);

    public static readonly JsonSerializerOptions SharedJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
}
