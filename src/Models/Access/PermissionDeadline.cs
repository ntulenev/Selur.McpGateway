namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Enforces the precision and lifetime of persisted access permissions.
/// </summary>
internal static class PermissionDeadline
{
    /// <summary>
    /// Checks that an optional expiry can be stored exactly and is in the future.
    /// </summary>
    /// <param name="value">
    /// The proposed expiration instant, or null for permanent access.
    /// </param>
    /// <param name="now">
    /// The time of the comparison or the committing transaction.
    /// </param>
    internal static void Validate(DateTimeOffset? value, DateTimeOffset now)
    {
        if (value is not { } deadline)
            return;
        if (deadline <= now)
            throw new ConflictException("Expired access cannot be activated.");
        var stored = DateTimeOffset.FromUnixTimeMilliseconds(
            deadline.ToUnixTimeMilliseconds());
        if (stored != deadline)
            throw new ConflictException(
                "Use a permission deadline with millisecond precision.");
    }
}
