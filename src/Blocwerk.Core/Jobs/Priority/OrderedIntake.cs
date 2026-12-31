// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Jobs.Priority;

/// <summary>
/// The order of an in-memory work queue: what is waiting is taken out of the channel, each id gets its place
/// (<see cref="JobPriority.SortAt"/>), and the first place goes next. Equal places keep their arrival order. For one reader.
/// </summary>
internal sealed class OrderedIntake(
    Func<CancellationToken, ValueTask<Guid>> dequeue,
    Func<(bool Found, Guid Id)> tryDequeue,
    Func<Guid, CancellationToken, Task<DateTimeOffset>> place)
{
    private readonly PriorityQueue<Guid, (DateTimeOffset SortAt, long Arrival)> waiting = new();
    private long arrivals;

    /// <summary>The next id to work on; waits while there is none.</summary>
    public async ValueTask<Guid> NextAsync(CancellationToken ct)
    {
        if (waiting.Count == 0)
        {
            await TakeAsync(await dequeue(ct), ct);
        }

        while (tryDequeue() is { Found: true } next)
        {
            await TakeAsync(next.Id, ct);
        }

        return waiting.Dequeue();
    }

    private async Task TakeAsync(Guid id, CancellationToken ct) => waiting.Enqueue(id, (await place(id, ct), arrivals++));
}
