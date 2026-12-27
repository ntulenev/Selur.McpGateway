namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Carries a service bearer key without including it in string formatting.
/// </summary>
public sealed class ServiceKey
{
    /// <summary>
    /// Checks the supplied bearer credential.
    /// </summary>
    /// <param name="value">
    /// A key obtained from the operator or protected storage.
    /// </param>
    public ServiceKey(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value.Length > MAX_LENGTH || value.Any(c => c <= ' ' || c > '~'))
        {
            throw new ArgumentException("Invalid service credential.");
        }

        Value = value;
    }

    /// <summary>
    /// Gets the credential for the downstream authorization header.
    /// </summary>
    public string Value { get; }

    private const int MAX_LENGTH = 4096;
}
