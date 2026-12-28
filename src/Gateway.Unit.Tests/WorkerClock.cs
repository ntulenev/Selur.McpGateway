using System.Threading.Channels;

using Moq;

namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class WorkerClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Assert.Equal(Timeout.InfiniteTimeSpan, period);
        Assert.True(_delays.Writer.TryWrite((dueTime, () => callback(state))));
        return Mock.Of<ITimer>();
    }

    internal async Task TickAsync(TimeSpan expected, CancellationToken token)
    {
        var next = await _delays.Reader.ReadAsync(token);
        Assert.Equal(expected, next.Delay);
        next.Fire();
    }

    private readonly Channel<(TimeSpan Delay, Action Fire)> _delays =
        Channel.CreateUnbounded<(TimeSpan, Action)>();
}
