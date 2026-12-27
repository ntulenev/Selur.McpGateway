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
    /// Names the storage configuration section.
    /// </summary>
    public const string SECTION = "Storage";
}
