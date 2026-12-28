namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// The observed effect of a dispatch under investigation.
/// </summary>
public sealed record FindingOutcome
{
    /// <summary>
    /// Checks the observed effect against the supported outcomes.
    /// </summary>
    /// <param name="value">
    /// The case-sensitive outcome label.
    /// </param>
    public FindingOutcome(string value)
    {
        if (value is not ("Applied" or "Not applied" or UNRESOLVED))
            throw new ArgumentException("Select a finding outcome.", nameof(value));
        Value = value;
    }

    /// <summary>
    /// Gets the label stored in the audit history.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Gets whether recording this result closes the investigation.
    /// </summary>
    public bool Resolves => Value != UNRESOLVED;

    /// <summary>
    /// Gets the result when the destination cannot confirm the effect.
    /// </summary>
    public static FindingOutcome Unknown { get; } = new(UNRESOLVED);

    private const string UNRESOLVED = "Still unknown";
}
