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
    Guid Id,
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
}
