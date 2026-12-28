namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// A predefined explanation recorded with a review decision.
/// </summary>
public sealed record ApprovalReason
{
    /// <summary>
    /// Validates the exact label shared by the console and audit history.
    /// </summary>
    /// <param name="value">
    /// The selected review reason.
    /// </param>
    public ApprovalReason(string value)
    {
        if (value is not ("Verified" or "Scheduled change"
            or "Outside scope" or "Insufficient evidence"))
        {
            throw new ArgumentException("Select a review reason.", nameof(value));
        }
        Value = value;
    }

    /// <summary>
    /// Gets the label stored with the decision.
    /// </summary>
    public string Value { get; }
}
