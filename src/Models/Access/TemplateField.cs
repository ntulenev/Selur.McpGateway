using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes an allowed input field in a portable grant.
/// </summary>
/// <param name="Name">
/// The input field.
/// </param>
/// <param name="Values">
/// Allowed strings, or an empty array for all valid values.
/// </param>
public sealed record TemplateField(
    string Name,
    ImmutableArray<string> Values);
