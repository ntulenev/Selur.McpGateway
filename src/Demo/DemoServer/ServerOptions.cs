namespace Selur.McpGateway.DemoServer;

/// <summary>
/// Carries one server's temporary service credential.
/// </summary>
internal sealed class ServerOptions
{
    /// <summary>
    /// Gets the bearer credential reserved for the gateway and test harness.
    /// </summary>
    public string Key { get; init; } = "";

    /// <summary>
    /// Names the configuration section for this service.
    /// </summary>
    internal const string SECTION = "DemoService";
}
