// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The waiting photos, taken in turns by owner: someone who uploads twenty photos does not make everyone else wait for
/// all twenty. Within one owner, first come first served. Thread-safe; <see cref="TakeAsync"/> waits for the next one.
/// </summary>
public sealed class TrainingDetectionLine
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, Queue<Guid>> byOwner = [];
    private readonly LinkedList<Guid> turns = new();
    private readonly HashSet<Guid> queued = [];
    private readonly SemaphoreSlim available = new(0);

    public void Add(Guid projectId, Guid ownerUserId)
    {
        lock (gate)
        {
            if (!queued.Add(projectId))
            {
                return;
            }

            if (!byOwner.TryGetValue(ownerUserId, out var mine))
            {
                byOwner[ownerUserId] = mine = new Queue<Guid>();
                turns.AddLast(ownerUserId);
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
            var owner = turns.First!.Value;
            turns.RemoveFirst();
            var mine = byOwner[owner];
            var next = mine.Dequeue();
            if (mine.Count > 0)
            {
                turns.AddLast(owner);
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
