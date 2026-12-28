using Selur.McpGateway.Logic;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class EditorCacheTests
{
    [Fact]
    public void ExpiredReplacementCannotDisplaceAnotherLiveComparison()
    {
        var clock = new TestClock();
        using var cache = new EditorCache<object>(clock);
        var current = new object();
        cache.Put("admin", clock.Now.AddMinutes(1), current);
        cache.Put("admin", clock.Now, new object());
        Assert.Same(current, cache.Get("admin"));
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Null(cache.Get("admin"));
    }

    [Fact]
    public void EvictsIdleRegistrationsAndProtectsNewDrafts()
    {
        var clock = new TestClock();
        using var cache = new EditorCache<object>(clock);
        var first = new object();
        var replacement = new object();
        var until = clock.Now.AddMinutes(1);
        cache.Put("author", until, first);
        cache.Put("author", until, replacement);
        cache.Remove("author", first);
        Assert.Same(replacement, cache.Get("author"));
        for (var index = 0; index < EditorCache<object>.CAPACITY; index++)
            cache.Put($"other-{index}", until.AddMinutes(1), new object());
        Assert.Null(cache.Get("author"));
        clock.Now = until.AddMinutes(1);
        Assert.Null(cache.Get("other-0"));
        Assert.Equal(EditorCache<object>.CAPACITY - 1, cache.Sweep());
        Assert.Equal(0, cache.Sweep());
    }
}
