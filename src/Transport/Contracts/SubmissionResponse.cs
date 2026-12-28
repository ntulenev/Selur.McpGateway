using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a submission.
/// </summary>
/// <param name="Revision">
/// The live revision at submission.
/// </param>
/// <param name="Until">
/// The exclusive review deadline.
/// </param>
/// <param name="Impact">
/// The affected bindings.
/// </param>
/// <param name="Approvals">
/// The affected call approvals.
/// </param>
/// <param name="Checks">
/// The submitted example results.
/// </param>
public sealed record SubmissionResponse(
    long Revision,
    DateTimeOffset Until,
    string[] Impact,
    string[] Approvals,
    SuiteResultResponse[] Checks)
{
    /// <summary>
    /// Maps the submission to the operator API.
    /// </summary>
    /// <param name="item">
    /// The submission to return.
    /// </param>
    public static SubmissionResponse From(Submission item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Revision,
            item.Until,
            [.. item.Impact],
            [.. item.Approvals.Select(id => id.Value.ToString("N"))],
            [.. item.Checks.Select(SuiteResultResponse.From)]);
    }
}
