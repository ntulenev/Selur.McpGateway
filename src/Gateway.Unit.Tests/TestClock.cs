namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class TestClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => Now;

    internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
}
