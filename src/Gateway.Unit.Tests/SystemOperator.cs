using Selur.McpGateway.Abstractions.Ports;

namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class SystemOperator : ICurrentOperator
{
    public string Name => "@system";
}
