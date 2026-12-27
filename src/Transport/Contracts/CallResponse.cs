namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Reports a completed call without client or service data.
/// </summary>
/// <param name="Timestamp">
/// The UTC start time.
/// </param>
/// <param name="Agent">
/// The account name.
/// </param>
/// <param name="Tool">
/// The qualified catalog name.
/// </param>
/// <param name="Allowed">
/// The access decision.
/// </param>
/// <param name="Outcome">
/// The execution result.
/// </param>
/// <param name="Milliseconds">
/// The duration in milliseconds.
/// </param>
public sealed record CallResponse(
    DateTimeOffset Timestamp,
    string Agent,
    string Tool,
    bool Allowed,
    string Outcome,
    double Milliseconds)
{
    /// <summary>
    /// Identifies a call across dispatch and recovery.
    /// </summary>
    public string Correlation { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Gets the stable pagination cursor.
    /// </summary>
    public long Sequence { get; init; }
}
