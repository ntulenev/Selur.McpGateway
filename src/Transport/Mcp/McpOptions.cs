namespace Selur.McpGateway.Transport.Mcp;

/// <summary>
/// Controls the total deadline for a downstream exchange.
/// </summary>
public sealed class McpOptions
{
    /// <summary>
    /// Gets the exchange timeout including initialization and discovery.
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(DEFAULT_SECONDS);

    /// <summary>
    /// Names the downstream options section.
    /// </summary>
    public const string SECTION = "Downstream";

    private const int DEFAULT_SECONDS = 15;
}
