using System.Security.Cryptography;
using System.Text;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Configures the optional operator webhook.
/// </summary>
public sealed class NotificationOptions
{
    /// <summary>
    /// Checks the destination against the gateway transport policy.
    /// </summary>
    public bool IsValid()
    {
        if (Endpoint == null)
        {
            return true;
        }

        if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out var address))
        {
            return false;
        }

        try
        {
            _ = new ServiceEndpoint(address);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Gets the configured address or null when notifications are disabled.
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>
    /// Gets the opaque routing key used to isolate events across host changes.
    /// </summary>
    internal string? Destination => Endpoint == null ? null :
        Convert.ToHexString(SHA256
            .HashData(Encoding.UTF8.GetBytes(new Uri(Endpoint).AbsoluteUri)));

    /// <summary>
    /// Names the host settings section.
    /// </summary>
    public const string SECTION = "Notifications";
}
