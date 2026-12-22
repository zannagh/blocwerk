// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;

namespace Blocwerk.Core.Services;

/// <summary>
/// How long comparing a password or code with its hash took last. A refused try waits about that long instead of comparing:
/// it costs the server nothing, and its answer comes no sooner than one that was compared.
/// </summary>
public static class ComparisonTime
{
    private static readonly TimeSpan Longest = TimeSpan.FromMilliseconds(500);
    private static long lastTicks = TimeSpan.FromMilliseconds(40).Ticks;

    /// <summary>Runs <paramref name="compare"/> and remembers how long it took.</summary>
    public static bool Of(Func<bool> compare)
    {
        var watch = Stopwatch.StartNew();
        var same = compare();
        Volatile.Write(ref lastTicks, Math.Min(watch.Elapsed.Ticks, Longest.Ticks));
        return same;
    }

    /// <summary>Waits as long as the last comparison took.</summary>
    public static Task PassAsync(CancellationToken ct = default) => Task.Delay(TimeSpan.FromTicks(Volatile.Read(ref lastTicks)), ct);
}
