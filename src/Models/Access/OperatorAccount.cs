namespace Selur.McpGateway.Models.Access;

/// <summary>
/// An operator with one explicit level of access.
/// </summary>
/// <param name="Id">
/// The operator name.
/// </param>
/// <param name="Permission">
/// The access level.
/// </param>
public sealed record OperatorAccount(
    OperatorId Id,
    string Permission)
{
    /// <summary>
    /// Enables all administrative operations.
    /// </summary>
    public const string ADMIN = "Administrator";

    /// <summary>
    /// Permits decisions on pending calls.
    /// </summary>
    public const string REVIEW = "Reviewer";

    /// <summary>
    /// Allows inspection only.
    /// </summary>
    public const string READ = "ReadOnly";

    /// <summary>
    /// Gets the durable identity of a named operator.
    /// </summary>
    public string? Registration { get; init; }
}
