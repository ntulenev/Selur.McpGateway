namespace Selur.McpGateway.Logic;

/// <summary>
/// Bounds short-lived editor state by owner count and absolute deadline.
/// </summary>
internal sealed class EditorCache<T> : IDisposable where T : class
{
    /// <summary>
    /// Schedules eviction even when all operators have left.
    /// </summary>
    /// <param name="clock">
    /// The host's policy clock.
    /// </param>
    internal EditorCache(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        _timer = clock.CreateTimer(_ => Sweep(), null, _interval, _interval);
    }

    /// <summary>
    /// Replaces one operator's entry and evicts the earliest deadline at capacity.
    /// </summary>
    /// <param name="owner">
    /// The stable registration key.
    /// </param>
    /// <param name="until">
    /// The exclusive expiration time.
    /// </param>
    /// <param name="value">
    /// The state to retain.
    /// </param>
    internal void Put(string owner, DateTimeOffset until, T value)
    {
        lock (_gate)
        {
            if (until <= _clock.GetUtcNow())
                return;
            if (!_items.ContainsKey(owner) && _items.Count >= CAPACITY)
                _items.Remove(_items.MinBy(item => item.Value.Until).Key);
            _items[owner] = (until, value);
        }
    }

    /// <summary>
    /// Returns a live entry, removing it immediately if it has expired.
    /// </summary>
    /// <param name="owner">
    /// The registration to look up.
    /// </param>
    internal T? Get(string owner)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(owner, out var item))
                return null;
            if (item.Until > _clock.GetUtcNow())
                return item.Value;
            _items.Remove(owner);
            return null;
        }
    }

    /// <summary>
    /// Removes a snapshot only if a newer draft has not replaced it.
    /// </summary>
    /// <param name="owner">
    /// The operator who published the draft.
    /// </param>
    /// <param name="expected">
    /// The previously retrieved instance.
    /// </param>
    internal void Remove(string owner, T expected)
    {
        lock (_gate)
        {
            if (_items.TryGetValue(owner, out var item) &&
                ReferenceEquals(item.Value, expected))
                _items.Remove(owner);
        }
    }

    /// <summary>
    /// Removes all expired entries and returns the number released.
    /// </summary>
    internal int Sweep()
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            var expired = _items.Where(pair => pair.Value.Until <= now)
                .Select(pair => pair.Key).ToArray();
            foreach (var owner in expired)
                _items.Remove(owner);
            return expired.Length;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _timer.Dispose();
        lock (_gate)
            _items.Clear();
    }

    /// <summary>
    /// Limits the number of retained operator registrations per cache.
    /// </summary>
    internal const int CAPACITY = 128;
    private static readonly TimeSpan _interval = TimeSpan.FromMinutes(1);
    private readonly Dictionary<string, (DateTimeOffset Until,
        T Value)> _items = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;
}
