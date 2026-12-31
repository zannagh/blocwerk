// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <content>What became of each photo, for its owner's list.</content>
public sealed partial class TrainingProjectService
{
    private async Task<IReadOnlyList<TrainingProjectItem>> WithStagesAsync(
        BlocwerkDbContext db, TrainingOwner owner, List<TrainingProjectItem> items, CancellationToken ct)
    {
        var mine = db.TrainingProjects.OwnedBy(owner);
        var versions = (await db.TrainingBundles.AsNoTracking()
                .Where(b => mine.Any(p => p.Id == b.ProjectId) && b.WithdrawnAt == null)
                .Select(b => new
                {
                    b.ProjectId,
                    Sent = new TrainingBundleItem(b.Id, b.Version, b.ConfirmedAt, b.ApprovedAt != null, b.RejectedAt != null, false, b.RejectionReason),
                })
                .ToListAsync(ct))
            .ToLookup(b => b.ProjectId, b => b.Sent);

        // A photo gets its split with its first download, and keeps it. A blurred one gets one too, but is left out.
        var sharpest = (settings?.Training ?? new TrainingSettings()).ExportMinSharpness;
        var used = (await db.TrainingProjects.AsNoTracking()
                .OwnedBy(owner)
                .Where(p => p.Sharpness >= sharpest && db.TrainingSplits.Any(s => s.ProjectId == p.Id))
                .Select(p => p.Id)
                .ToListAsync(ct))
            .ToHashSet();

        return [.. items.Select(i => WithStage(i, [.. versions[i.Id]], used.Contains(i.Id)))];
    }

    // As the download does: the newest approved version counts, whatever became of a newer one. That is the note.
    private static TrainingProjectItem WithStage(TrainingProjectItem item, IReadOnlyList<TrainingBundleItem> versions, bool used)
    {
        if (item.State == TrainingProjectState.Withdrawn)
        {
            return item with { Stage = TrainingPhotoStage.TakenBack };
        }

        var newest = versions.MaxBy(v => v.Version);
        var open = item.State == TrainingProjectState.Draft || newest is null;
        item = item with { Reason = !open && newest is { Rejected: true } ? newest.Reason : null };
        if (versions.Any(v => v.Approved))
        {
            return item with
            {
                Stage = used ? TrainingPhotoStage.Used : TrainingPhotoStage.Approved,
                Note = open ? TrainingPhotoNote.ChangesNotSent
                    : newest!.Approved ? TrainingPhotoNote.None
                    : newest.Rejected ? TrainingPhotoNote.NewerNotTaken
                    : TrainingPhotoNote.NewerWaits,
            };
        }

        if (used)
        {
            return item with
            {
                Stage = TrainingPhotoStage.Used,
                Note = open || newest!.Rejected ? TrainingPhotoNote.LeftOutNow : TrainingPhotoNote.LeftOutNowNewerWaits,
            };
        }

        return item with
        {
            Stage = open ? TrainingPhotoStage.NotFinished : newest!.Rejected ? TrainingPhotoStage.NotUsed : TrainingPhotoStage.Waiting,
        };
    }
}
