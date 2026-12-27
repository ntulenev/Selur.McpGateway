namespace Selur.McpGateway.Persistence;

/// <summary>
/// Specifies the location of durable gateway state.
/// </summary>
public sealed class StorageOptions
{
    /// <summary>
    /// Gets the path to the SQLite file.
    /// </summary>
    public string Path { get; set; } = ".selur/gateway.db";

    /// <summary>
    /// Gets the optional private directory for portable Data Protection keys.
    /// </summary>
    public string? KeyRing { get; set; }

    /// <summary>
    /// Gets the stable Data Protection application discriminator.
    /// </summary>
    public string? ApplicationName { get; set; }

    /// <summary>
    /// Names the storage configuration section.
    /// </summary>
    public const string SECTION = "Storage";
}
