namespace Selur.McpGateway.Gateway.Integration.Tests;

internal sealed class TestClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => Now;

    internal static DateTimeOffset UtcMilliseconds() =>
        DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    internal DateTimeOffset Now { get; set; } = UtcMilliseconds();
}
