namespace Selur.McpGateway.Gateway.Tests;

internal sealed class TestClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => Now;

    internal DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
}
