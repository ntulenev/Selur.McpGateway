using System.Collections.Immutable;
using System.Text.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Preserves the journal, proposal and baseline formats across schema upgrades.
/// </summary>
internal static class PolicyJson
{
    /// <summary>
    /// Serializes approved parameter names for persisted tool definitions.
    /// </summary>
    /// <param name="fields">
    /// The field names in catalog order.
    /// </param>
    internal static string Encode(ImmutableArray<ParameterName> fields) =>
        JsonSerializer.Serialize(fields.Select(p => p.Value));

    /// <summary>
    /// Encodes a stored policy record.
    /// </summary>
    /// <param name="value">
    /// The captured policy.
    /// </param>
    internal static string Serialize<T>(T value) =>
        JsonSerializer.Serialize(value, _options);

    /// <summary>
    /// Restores a policy record with validated identifiers.
    /// </summary>
    /// <param name="json">
    /// The exact JSON from SQLite.
    /// </param>
    internal static T Deserialize<T>(string json) where T : class =>
        JsonSerializer.Deserialize<T>(json, _options) ??
            throw new JsonException("Missing policy data.");

    private static readonly JsonSerializerOptions _options = new()
    {
        Converters =
        {
            new StoredParameterRule(),
            new StoredIdentifier<ApprovalId>(s => new(Guid.ParseExact(s, "N")),
                id => id.Value.ToString("N")),
            new StoredIdentifier<DraftId>(s => new(Guid.Parse(s)),
                id => id.Value.ToString("D")),
            new StoredIdentifier<RegistrationId>(s => new(s), id => id.Value),
            new StoredIdentifier<PermissionVersion>(s => new(s), id => id.Value),
            new StoredIdentifier<ControlVersion>(s => new(s), id => id.Value)
        }
    };
}
