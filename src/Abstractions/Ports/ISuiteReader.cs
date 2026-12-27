using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Reads current policy tests without modifying them.
/// </summary>
public interface ISuiteReader
{
    /// <summary>
    /// Lists the current revision of each policy test suite.
    /// </summary>
    ImmutableArray<PolicySuite> Suites();
}
