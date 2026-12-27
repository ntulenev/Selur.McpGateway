namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Validates the interval for a planned credential transition.
/// </summary>
/// <param name="Until">
/// The exclusive retirement deadline.
/// </param>
public sealed record HandoverWindow(
    DateTimeOffset Until)
{
    /// <summary>
    /// Validates the deadline inside the transaction starting the handover.
    /// </summary>
    /// <param name="now">
    /// The authoritative UTC time.
    /// </param>
    public void Validate(DateTimeOffset now)
    {
        if (Until.ToUnixTimeMilliseconds() <= now.ToUnixTimeMilliseconds() ||
            Until > now.AddDays(1))
        {
            throw new ArgumentException("Choose a future deadline within 24 hours.");
        }
    }
}
