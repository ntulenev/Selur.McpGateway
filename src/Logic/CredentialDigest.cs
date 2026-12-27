using System.Security.Cryptography;
using System.Text;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Formats credential and discovery digests consistently.
/// </summary>
internal static class CredentialDigest
{
    /// <summary>
    /// Returns the stable digest of an exact UTF-8 string.
    /// </summary>
    /// <param name="value">
    /// The token or serialized catalog.
    /// </param>
    internal static string Compute(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
