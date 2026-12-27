using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a case result.
/// </summary>
/// <param name="Agent">
/// The synthetic agent name.
/// </param>
/// <param name="Tool">
/// The qualified tool.
/// </param>
/// <param name="Expected">
/// The expected decision.
/// </param>
/// <param name="Before">
/// The active policy outcome.
/// </param>
/// <param name="BeforeReason">
/// The active explanation.
/// </param>
/// <param name="After">
/// The proposed outcome.
/// </param>
/// <param name="AfterReason">
/// The proposed explanation.
/// </param>
public sealed record CaseResultResponse(
    string Agent,
    string Tool,
    string Expected,
    string Before,
    string BeforeReason,
    string After,
    string AfterReason)
{
    /// <summary>
    /// Maps the case result to the operator API.
    /// </summary>
    /// <param name="item">
    /// The case result to return.
    /// </param>
    public static CaseResultResponse From(CaseResult item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Agent,
            item.Tool,
            item.Expected,
            item.Before,
            item.BeforeReason,
            item.After,
            item.AfterReason);
    }
}
