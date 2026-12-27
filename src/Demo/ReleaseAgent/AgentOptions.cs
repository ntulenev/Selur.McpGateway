namespace Selur.McpGateway.ReleaseAgent;

/// <summary>
/// Defines the gateway connection and the opt-in live model settings.
/// </summary>
internal sealed class AgentOptions
{
    /// <summary>
    /// Gets the loopback MCP endpoint of the temporary gateway.
    /// </summary>
    public Uri? Endpoint { get; init; }

    /// <summary>
    /// Gets the project-scoped agent credential.
    /// </summary>
    public string Token { get; init; } = "";

    /// <summary>
    /// Indicates that calls to the OpenAI API are enabled.
    /// </summary>
    public bool Live { get; init; }

    /// <summary>
    /// Gets the model used for the release report.
    /// </summary>
    public string Model { get; init; } = "gpt-4.1-mini";

    /// <summary>
    /// Gets the API key supplied to the live agent process.
    /// </summary>
    public string ApiKey { get; set; } = "";

    /// <summary>
    /// Names the configuration section used by the demo runner.
    /// </summary>
    internal const string SECTION = "DemoAgent";
}
