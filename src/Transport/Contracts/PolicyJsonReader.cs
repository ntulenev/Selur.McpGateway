using System.Text.Json;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Reads policy documents without losing duplicate properties.
/// </summary>
internal static class PolicyJsonReader
{
    /// <summary>
    /// Binds a policy document using strict property handling.
    /// </summary>
    /// <param name="input">
    /// The original JSON document.
    /// </param>
    internal static T Read<T>(JsonElement input) where T : class
    {
        try
        {
            return input.Deserialize<T>(_format)
                ?? throw new ArgumentException("Supply a policy document.");
        }
        catch (JsonException error)
        {
            throw new ArgumentException("Check the policy JSON.", nameof(input), error);
        }
    }

    private static readonly JsonSerializerOptions _format =
        new(JsonSerializerDefaults.Web)
        {
            AllowDuplicateProperties = false,
            RespectRequiredConstructorParameters = true
        };
}
