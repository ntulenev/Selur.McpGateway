namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Restricts service connections to HTTPS or local development endpoints.
/// </summary>
public sealed record ServiceEndpoint
{
    /// <summary>
    /// Rejects embedded credentials, query secrets and insecure remote transport.
    /// </summary>
    /// <param name="address">
    /// The absolute Streamable HTTP endpoint.
    /// </param>
    public ServiceEndpoint(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri || address.UserInfo.Length != 0 ||
            address.Fragment.Length != 0 ||
            address.Query.Length != 0 || !(address.Scheme == Uri.UriSchemeHttps ||
            address.Scheme == Uri.UriSchemeHttp && address.IsLoopback))
        {
            throw new ArgumentException(
                "Use HTTPS or loopback HTTP without credentials or query.",
                nameof(address));
        }

        Address = address;
    }

    /// <summary>
    /// Gets the verified service address.
    /// </summary>
    public Uri Address { get; }
}
