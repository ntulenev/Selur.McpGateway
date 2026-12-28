using System.Collections.Immutable;

using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Freezes a comparison without retaining a usable draft ID.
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
public sealed record Submission(
    long Revision,
    DateTimeOffset Until,
    ImmutableArray<string> Impact,
    ImmutableArray<ApprovalId> Approvals,
    ImmutableArray<SuiteResult> Checks)
{

    /// <summary>
    /// Requires the review to match the submitted policy and examples.
    /// </summary>
    /// <param name="revision">
    /// The live revision.
    /// </param>
    /// <param name="preview">
    /// The fresh comparison.
    /// </param>
    /// <param name="now">
    /// The time at verification.
    /// </param>
    public void Verify(long revision, PolicyPreview preview, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (revision != Revision || now >= Until ||
            !Impact.SequenceEqual(preview.Impact) ||
            !Approvals.SequenceEqual(preview.Approvals) ||
                Checks.Length != preview.Checks.Length ||
            Checks.Zip(preview.Checks).Any(pair => pair.First.Name != pair.Second.Name ||
                pair.First.Version != pair.Second.Version ||
                    pair.First.Required != pair.Second.Required ||
                !pair.First.Results.SequenceEqual(pair.Second.Results)))
            throw new ConflictException(
                "The comparison changed or expired. Ask the author to resubmit.");
    }
}
