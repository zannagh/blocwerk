// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The waiting photos, taken in turns by owner: someone who uploads twenty photos does not make everyone else wait for
/// all twenty. Signed-in people go before visitors without an account. Within one owner, first come first served. Thread-safe; <see cref="TakeAsync"/> waits for the next one.
/// </summary>
public sealed class TrainingDetectionLine
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, Queue<Guid>> byOwner = [];
    private readonly LinkedList<Guid> turns = new();
    private readonly LinkedList<Guid> guestTurns = new();
    private readonly HashSet<Guid> queued = [];
    private readonly SemaphoreSlim available = new(0);

    public void Add(Guid projectId, Guid ownerId, bool guest = false)
    {
        lock (gate)
        {
            if (!queued.Add(projectId))
            {
                return;
            }

            if (!byOwner.TryGetValue(ownerId, out var mine))
            {
                byOwner[ownerId] = mine = new Queue<Guid>();
                (guest ? guestTurns : turns).AddLast(ownerId);
            }

            mine.Enqueue(projectId);
        }

        available.Release();
    }

    public async Task<Guid> TakeAsync(CancellationToken ct)
    {
        await available.WaitAsync(ct);
        lock (gate)
        {
            var from = turns.Count > 0 ? turns : guestTurns;
            var owner = from.First!.Value;
            from.RemoveFirst();
            var mine = byOwner[owner];
            var next = mine.Dequeue();
            if (mine.Count > 0)
            {
                from.AddLast(owner);
            }
            else
            {
                byOwner.Remove(owner);
            }

            queued.Remove(next);
            return next;
        }
    }
}
