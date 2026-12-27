// A host restart clears process-wide SQLite pools. Keep independent fixtures and latency measurements isolated.
// Concurrency tests still submit overlapping calls inside their own fixtures.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
