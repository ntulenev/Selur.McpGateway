namespace Selur.McpGateway.Security;

/// <summary>
/// Defines the operator credential independently of agent tokens.
/// </summary>
internal sealed class OperatorOptions
{
    /// <summary>
    /// Gets the high-entropy secret supplied by the deployment.
    /// </summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>
    /// Enables the deployment recovery credential during initial setup.
    /// </summary>
    public bool BootstrapEnabled { get; set; } = true;

    /// <summary>
    /// Names the operator configuration section.
    /// </summary>
    internal const string SECTION = "Operator";

    /// <summary>
    /// Requires a minimum token length to reject accidental short credentials.
    /// </summary>
    internal const int MIN_LENGTH = 32;
}
