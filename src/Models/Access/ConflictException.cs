namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Indicates a stale update or conflicting registration.
/// </summary>
public sealed class ConflictException : Exception
{
    /// <summary>
    /// Explains which registration or policy conflicted.
    /// </summary>
    /// <param name="message">
    /// The safe reason for the conflict.
    /// </param>
    public ConflictException(string message) : base(message)
    {
    }
}
