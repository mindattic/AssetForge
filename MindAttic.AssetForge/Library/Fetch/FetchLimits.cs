namespace MindAttic.AssetForge.Library.Fetch;

/// <summary>Spaces out the requests to each host.</summary>
/// <param name="interval">The least time between two requests to one host.</param>
/// <param name="time">The clock.</param>
/// <param name="delay">Waits; <see cref="Task.Delay(TimeSpan, CancellationToken)"/> unless given.</param>
public sealed class HostThrottle(TimeSpan interval, TimeProvider? time = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>One request every two seconds.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<string, DateTimeOffset> _last = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Waits until <paramref name="host"/> may be asked again; <paramref name="atLeast"/> is what the host
    /// itself asks for.</summary>
    public async Task Wait(string host, TimeSpan? atLeast, CancellationToken cancel)
    {
        var gap = atLeast > interval ? atLeast.Value : interval;
        if (_last.TryGetValue(host, out var last) && last + gap - _time.GetUtcNow() is { Ticks: > 0 } wait)
            await Pause(wait, cancel);
        _last[host] = _time.GetUtcNow();
    }

    /// <summary>Waits this long.</summary>
    public Task Pause(TimeSpan wait, CancellationToken cancel) => (delay ?? Task.Delay)(wait, cancel);
}

/// <summary>Stops a run before the drive gets too full or the run's budget is spent.</summary>
/// <param name="freeSpace">The drive's free bytes now.</param>
/// <param name="budget">The most bytes this run may write, or null for no limit.</param>
/// <param name="margin">The free bytes to leave on the drive.</param>
public sealed class FreeSpaceGuard(Func<long> freeSpace, long? budget = null, long margin = FreeSpaceGuard.DefaultMargin)
{
    /// <summary>50 GB stays free.</summary>
    public const long DefaultMargin = 50_000_000_000;

    // Asking the drive for every block read would be slow.
    private const long CheckEvery = 256 * 1024 * 1024;
    private long _sinceCheck;

    /// <summary>What the run has downloaded so far.</summary>
    public long Spent { get; private set; }

    /// <summary>A guard for the drive holding <paramref name="folder"/>.</summary>
    public static FreeSpaceGuard For(string folder, long? budget = null) =>
        new(() => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace, budget);

    /// <summary>Throws when a download of this size would not fit in the drive or the budget.</summary>
    public void CheckDownload(long bytes)
    {
        if (budget is { } limit && Spent + bytes > limit)
            throw new FetchStoppedException($"the next download ({Gb(bytes)}) would pass this run's {Gb(limit)} limit");
        CheckSpace(bytes);
    }

    /// <summary>Throws when writing this many bytes would leave too little free space.</summary>
    public void CheckSpace(long bytes)
    {
        var free = freeSpace();
        if (free - bytes < margin)
            throw new FetchStoppedException($"{Gb(free)} free on the drive: {Gb(bytes)} more would leave less than {Gb(margin)}");
    }

    /// <summary>Counts downloaded bytes, for downloads that did not state their size.</summary>
    public void Spend(long bytes)
    {
        Spent += bytes;
        _sinceCheck += bytes;
        if (budget is { } limit && Spent > limit) throw new FetchStoppedException($"this run's {Gb(limit)} limit is reached");
        if (_sinceCheck < CheckEvery) return;
        _sinceCheck = 0;
        CheckSpace(0);
    }

    private static string Gb(long bytes) => FormattableString.Invariant($"{bytes / 1e9:0.##} GB");
}
