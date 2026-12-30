// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <content>What became of each photo, for its owner's list.</content>
public sealed partial class TrainingProjectService
{
    private async Task<IReadOnlyList<TrainingProjectItem>> WithStagesAsync(
        BlocwerkDbContext db, Guid ownerId, List<TrainingProjectItem> items, CancellationToken ct)
    {
        var versions = (await db.TrainingBundles.AsNoTracking()
                .Where(b => b.Project.OwnerUserId == ownerId)
                .Select(b => new { b.ProjectId, b.Version, Approved = b.ApprovedAt != null, Rejected = b.RejectedAt != null })
                .ToListAsync(ct))
            .GroupBy(b => b.ProjectId)
            .ToDictionary(g => g.Key, g => g.MaxBy(b => b.Version)!);

        // A photo gets its split with its first download, and keeps it. A blurred one gets one too, but is left out.
        var sharpest = (settings?.Training ?? new TrainingSettings()).ExportMinSharpness;
        var used = (await db.TrainingProjects.AsNoTracking()
                .Where(p => p.OwnerUserId == ownerId && p.Sharpness >= sharpest && db.TrainingSplits.Any(s => s.ProjectId == p.Id))
                .Select(p => p.Id)
                .ToListAsync(ct))
            .ToHashSet();

        TrainingPhotoStage StageOf(TrainingProjectItem item)
        {
            if (item.State == TrainingProjectState.Withdrawn)
            {
                return TrainingPhotoStage.TakenBack;
            }

            if (used.Contains(item.Id))
            {
                return TrainingPhotoStage.Used;
            }

            if (item.State == TrainingProjectState.Draft || !versions.TryGetValue(item.Id, out var newest))
            {
                return TrainingPhotoStage.NotFinished;
            }

            return newest.Approved ? TrainingPhotoStage.Approved : newest.Rejected ? TrainingPhotoStage.NotUsed : TrainingPhotoStage.Waiting;
        }

        return [.. items.Select(i => i with { Stage = StageOf(i) })];
    }
}
