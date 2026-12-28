namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Preserves an operator observation without rewriting a dispatch result.
/// </summary>
/// <param name="At">
/// The observation timestamp.
/// </param>
/// <param name="Actor">
/// The authenticated operator.
/// </param>
/// <param name="Result">
/// The observed effect.
/// </param>
/// <param name="Evidence">
/// A short case reference.
/// </param>
public sealed record Finding(
    string At,
    string Actor,
    FindingOutcome Result,
    EvidenceReference Evidence);
