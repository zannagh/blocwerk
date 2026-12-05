// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <summary>The per-user limits: stored bytes and number of projects, everything stored counted, not a time window.</summary>
public sealed class TrainingQuota(BlocwerkSettings settings)
{
    public async Task<TrainingUsage> UsageAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var sizes = await db.TrainingProjects.AsNoTracking()
            .Where(p => p.OwnerUserId == userId && p.State != Enums.TrainingProjectState.Withdrawn)
            .Select(p => p.StoredBytes)
            .ToListAsync(ct);
        return new TrainingUsage(sizes.Count, sizes.Sum(), settings.Training.MaxProjectsPerUser, settings.Training.QuotaBytes);
    }

    /// <summary>Throws when one more project of <paramref name="incomingBytes"/> does not fit.</summary>
    public async Task EnsureRoomAsync(BlocwerkDbContext db, Guid userId, long incomingBytes, CancellationToken ct)
    {
        var usage = await UsageAsync(db, userId, ct);
        if (usage.Projects >= usage.MaxProjects)
        {
            throw new TrainingRefusedException($"You have {usage.Projects} training projects, the most allowed. Delete one first.");
        }

        if (usage.Bytes + Math.Max(0, incomingBytes) > usage.MaxBytes)
        {
            throw new TrainingRefusedException(
                $"Your training photos would take more than {TrainingUsage.Megabytes(usage.MaxBytes)} MB. Delete a project first.");
        }
    }
}
