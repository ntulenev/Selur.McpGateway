namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Represents one tool grant for a named role.
/// </summary>
/// <param name="Role">
/// The access role.
/// </param>
/// <param name="Source">
/// The service prefix.
/// </param>
/// <param name="Tool">
/// The original tool name.
/// </param>
/// <param name="Rules">
/// The permitted input fields.
/// </param>
public sealed record PolicyContract(
    string Role,
    string Source,
    string Tool,
    RuleContract[] Rules)
{
    /// <summary>
    /// Gets the exclusive access deadline, or null for permanent access.
    /// </summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>
    /// Gets the optional precondition for direct policy changes.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PolicyConditionRequest? Condition { get; init; }
}
