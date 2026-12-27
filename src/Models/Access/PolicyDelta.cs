namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Links two retained values of one policy target.
/// </summary>
/// <param name="Before">
/// The value before the transaction.
/// </param>
/// <param name="After">
/// The value committed with the revision.
/// </param>
public sealed record PolicyDelta(
    PolicyPoint Before,
    PolicyPoint After)
{

    /// <summary>
    /// Determines whether the stored edit can reverse any part of this change.
    /// </summary>
    public bool SupportsReversal() =>
        After.Edit.Assignment != null || After.Edit.Role != null ||
        Before.Edit.Enabled != After.Edit.Enabled;
}
