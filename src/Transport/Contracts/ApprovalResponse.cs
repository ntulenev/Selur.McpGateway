using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of an approval.
/// </summary>
/// <param name="Id">
/// The opaque review reference.
/// </param>
/// <param name="Agent">
/// The requesting agent.
/// </param>
/// <param name="Tool">
/// The qualified tool.
/// </param>
/// <param name="Project">
/// The validated project.
/// </param>
/// <param name="Fields">
/// Names of arguments without their values.
/// </param>
/// <param name="Expires">
/// The exclusive retry deadline.
/// </param>
/// <param name="Status">
/// The current state.
/// </param>
/// <param name="Reviewer">
/// The deciding operator.
/// </param>
/// <param name="Reason">
/// The selected decision reason.
/// </param>
public sealed record ApprovalResponse(
    string Id,
    string Agent,
    string Tool,
    string Project,
    string Fields,
    DateTimeOffset Expires,
    string Status,
    string? Reviewer,
    string? Reason)
{
    /// <summary>
    /// Maps the approval to the operator API.
    /// </summary>
    /// <param name="item">
    /// The approval to return.
    /// </param>
    public static ApprovalResponse From(Approval item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Id.Value.ToString("N"),
            item.Agent,
            item.Tool,
            item.Project,
            item.Fields,
            item.Expires,
            item.Status,
            item.Reviewer,
            item.Reason?.Value);
    }
}
