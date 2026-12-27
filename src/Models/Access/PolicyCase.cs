using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes a synthetic example independent of captured traffic.
/// </summary>
/// <param name="Agent">
/// The simulated identity.
/// </param>
/// <param name="Tool">
/// The qualified tool under test.
/// </param>
/// <param name="Arguments">
/// The synthetic scalar inputs including any project.
/// </param>
/// <param name="Expected">
/// The required policy outcome.
/// </param>
public sealed record PolicyCase(
    AgentId Agent,
    ToolId Tool,
    ImmutableArray<Argument> Arguments,
    string Expected);
