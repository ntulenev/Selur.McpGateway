namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes a versioned work item owned by a named administrator.
/// </summary>
/// <param name="Id">
/// The saved proposal ID.
/// </param>
/// <param name="Version">
/// The optimistic concurrency version.
/// </param>
/// <param name="Title">
/// A short label.
/// </param>
/// <param name="Author">
/// The originating administrator.
/// </param>
/// <param name="Updated">
/// The last edit time.
/// </param>
/// <param name="Plan">
/// The saved targets and intent.
/// </param>
public sealed record Proposal(
    ProposalId Id,
    long Version,
    string Title,
    string Author,
    DateTimeOffset Updated,
    ProposalPlan Plan)
{
    /// <summary>
    /// Validates a short private proposal label.
    /// </summary>
    /// <param name="title">
    /// The requested name.
    /// </param>
    public static string Label(string title)
    {
        const int maxLength = 80;
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Length > maxLength || title.Any(char.IsControl))
            throw new ArgumentException("Choose a shorter name.");
        return title.Trim();
    }

    /// <summary>
    /// Gets the lifecycle state.
    /// </summary>
    public string Status { get; init; } = "Private";

    /// <summary>
    /// Gets the frozen comparison pending review.
    /// </summary>
    public Submission? Submission { get; init; }

    /// <summary>
    /// Validates a response against the current state and ownership.
    /// </summary>
    /// <param name="action">
    /// The requested transition.
    /// </param>
    /// <param name="owner">
    /// Whether the responder owns this proposal.
    /// </param>
    public string Respond(string action, bool owner) => (Status, action, owner) switch
    {
        ("Submitted", "withdraw", true) => "Withdrawn",
        ("Submitted", "return", false) => "Changes requested",
        ("Submitted", "decline", false) => "Declined",
        _ => throw new ConflictException("This request is unavailable for that action.")
    };
}
