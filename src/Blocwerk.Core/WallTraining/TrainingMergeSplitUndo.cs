// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The app's training merges and splits that can be undone, in memory and bounded: of each user the newest one only (an
/// older one could not succeed, the stamp moved on), for <see cref="Lifetime"/>. A restart forgets them.
/// </summary>
public sealed class TrainingMergeSplitUndo : ITrainingUndoSteps, IDisposable
{
    /// <summary>The most users kept at once; the one who changed longest ago goes first.</summary>
    public const int MaxUsers = 200;

    /// <summary>How long a step can be undone.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    /// <summary>How often expired steps are let go when nobody calls.</summary>
    public static readonly TimeSpan SweepEvery = TimeSpan.FromMinutes(5);

    private readonly TimeProvider clock;
    private readonly ITimer sweep;
    private readonly Dictionary<Guid, (Guid ProjectId, TrainingUndoStep Step)> byUser = [];
    private readonly Lock gate = new();

    public TrainingMergeSplitUndo(TimeProvider? time = null)
    {
        clock = time ?? TimeProvider.System;
        sweep = clock.CreateTimer(_ => DropExpired(), null, SweepEvery, SweepEvery);
    }

    /// <summary>How many steps are held.</summary>
    internal int Count
    {
        get
        {
            lock (gate)
            {
                return byUser.Count;
            }
        }
    }

    /// <summary>Keeps a step in place of the user's one before.</summary>
    public void Add(Guid userId, Guid projectId, Guid batchId, int stamp, TrainingLabels before)
    {
        lock (gate)
        {
            DropExpired();
            byUser[userId] = (projectId, new TrainingUndoStep(batchId, stamp, before, clock.GetUtcNow()));
            if (byUser.Count > MaxUsers)
            {
                byUser.Remove(byUser.MinBy(entry => entry.Value.Step.At).Key);
            }
        }
    }

    public TrainingUndoStep? Take(Guid userId, Guid projectId, Guid batchId)
    {
        lock (gate)
        {
            DropExpired();
            if (!byUser.TryGetValue(userId, out var kept) || kept.ProjectId != projectId || kept.Step.BatchId != batchId)
            {
                return null;
            }

            byUser.Remove(userId);
            return kept.Step;
        }
    }

    public void Dispose() => sweep.Dispose();

    private void DropExpired()
    {
        lock (gate)
        {
            var oldest = clock.GetUtcNow() - Lifetime;
            foreach (var (userId, kept) in byUser.ToList())
            {
                if (kept.Step.At < oldest)
                {
                    byUser.Remove(userId);
                }
            }
        }
    }
}
