using System.Collections.Immutable;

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
    ImmutableArray<string> Approvals,
    ImmutableArray<SuiteResult> Checks);
