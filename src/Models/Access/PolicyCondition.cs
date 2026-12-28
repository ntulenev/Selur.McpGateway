namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies the directory and target state seen by a direct editor.
/// </summary>
/// <param name="Revision">
/// The directory revision loaded by the operator.
/// </param>
/// <param name="Create">
/// True when the permission must be absent, false for an existing target.
/// </param>
public sealed record PolicyCondition(long Revision, bool Create);
