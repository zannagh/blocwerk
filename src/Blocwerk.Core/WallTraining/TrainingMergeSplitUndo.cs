// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The training merges and splits that can be undone, in memory and bounded: of each user those of one project only, the
/// newest <see cref="MaxSteps"/>, for <see cref="Lifetime"/>. A restart forgets them, as a reload of the web's page does.
/// </summary>
public sealed class TrainingMergeSplitUndo(TimeProvider? time = null)
{
    /// <summary>The most steps kept for a user.</summary>
    public const int MaxSteps = 20;

    /// <summary>The most users kept at once; the one who changed longest ago goes first.</summary>
    public const int MaxUsers = 200;

    /// <summary>How long a step can be undone.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Dictionary<Guid, (Guid ProjectId, List<TrainingUndoStep> Steps)> byUser = [];
    private readonly Lock gate = new();

    /// <summary>Keeps a step. One of another project forgets those of the project before.</summary>
    public void Add(Guid userId, Guid projectId, Guid batchId, int stamp, TrainingLabels before)
    {
        lock (gate)
        {
            DropExpired();
            var steps = byUser.TryGetValue(userId, out var kept) && kept.ProjectId == projectId ? kept.Steps : [];
            steps.Add(new TrainingUndoStep(batchId, stamp, before, clock.GetUtcNow()));
            if (steps.Count > MaxSteps)
            {
                steps.RemoveRange(0, steps.Count - MaxSteps);
            }

            byUser[userId] = (projectId, steps);
            if (byUser.Count > MaxUsers)
            {
                byUser.Remove(byUser.MinBy(entry => entry.Value.Steps[^1].At).Key);
            }
        }
    }

    /// <summary>The user's step of this project, taken out; null when there is none any more.</summary>
    public TrainingUndoStep? Take(Guid userId, Guid projectId, Guid batchId)
    {
        lock (gate)
        {
            DropExpired();
            if (!byUser.TryGetValue(userId, out var kept) || kept.ProjectId != projectId
                || kept.Steps.Find(s => s.BatchId == batchId) is not { } step)
            {
                return null;
            }

            kept.Steps.Remove(step);
            if (kept.Steps.Count == 0)
            {
                byUser.Remove(userId);
            }

            return step;
        }
    }

    private void DropExpired()
    {
        var oldest = clock.GetUtcNow() - Lifetime;
        foreach (var (userId, kept) in byUser.ToList())
        {
            kept.Steps.RemoveAll(s => s.At < oldest);
            if (kept.Steps.Count == 0)
            {
                byUser.Remove(userId);
            }
        }
    }
}
