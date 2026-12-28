// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>Taking down what somebody barred left behind.</summary>
public sealed partial class GymBarService
{
    /// <summary>The refusal without a bar: the person could still add more.</summary>
    public const string BarFirstMessage = "This bar is not there any more.";

    /// <summary>The refusal for somebody who helps run the gym now.</summary>
    public const string HasRoleMessage = "They help run this gym now, so what they added stays.";

    /// <inheritdoc />
    public async Task<int> TakeDownAsync(Guid gymId, Guid barId, CancellationToken ct = default)
    {
        var (db, admin) = await OpenAsync(gymId, ct);
        await using var held = db;
        if (await db.GymBars.IgnoreQueryFilters().Where(b => b.GymId == gymId && b.Id == barId).Select(b => (Guid?)b.UserId).FirstOrDefaultAsync(ct) is not { } userId)
        {
            throw new UserFacingException(BarFirstMessage);
        }

        if (await db.GymMembers.IgnoreQueryFilters().AnyAsync(m => m.GymId == gymId && m.UserId == userId, ct))
        {
            throw new UserFacingException(HasRoleMessage);
        }

        // One section after the other, each on its own context: a context opens one section.
        var sections = await db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && w.Kind == WallKind.Section).Select(w => w.Id).ToListAsync(ct);
        var gone = 0;
        foreach (var sectionId in sections)
        {
            gone += await TakeDownInAsync(gymId, sectionId, userId, admin, ct);
        }

        if (gone > 0)
        {
            logger.LogWarning("{Count} items of user {UserId} taken down in gym {GymId} by {AdminId}", gone, userId, gymId, admin);
        }

        return gone;
    }

    private async Task<int> TakeDownInAsync(Guid gymId, Guid sectionId, Guid userId, Guid admin, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = admin;
        if (!await GymClimberAccess.OpenAsync(db, sectionId, admin, SectionAccess.Manage, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        var comments = await db.BoulderComments.IgnoreQueryFilters().Where(c => c.UserId == userId && c.Boulder.WallId == sectionId).ToListAsync(ct);
        var ratings = await db.BoulderRatings.IgnoreQueryFilters().Where(r => r.UserId == userId && r.Boulder.WallId == sectionId).ToListAsync(ct);
        var boulders = await db.Boulders.IgnoreQueryFilters().Where(b => b.CreatedByUserId == userId && b.WallId == sectionId && b.TakenDown == null).ToListAsync(ct);
        var votes = await db.GradeVotes.IgnoreQueryFilters().Where(v => v.UserId == userId && v.Boulder.WallId == sectionId).ToListAsync(ct);
        var styles = await db.BoulderStyleVotes.IgnoreQueryFilters().Where(v => v.UserId == userId && v.Boulder.WallId == sectionId).ToListAsync(ct);
        var clips = db.BetaVideos.IgnoreQueryFilters().Where(v => v.UploadedByUserId == userId && v.Boulder.WallId == sectionId);
        var gone = comments.Count + ratings.Count + boulders.Count + votes.Count + styles.Count;
        db.BoulderComments.RemoveRange(comments);
        db.GradeVotes.RemoveRange(votes);
        db.BoulderStyleVotes.RemoveRange(styles);
        db.BoulderRatings.RemoveRange(ratings);
        foreach (var boulder in boulders)
        {
            SectionBoulders.Mark(boulder, BoulderTakeDown.ByGym);
        }

        // Entries per section, each only for what is gone: a take-down that stops halfway is in the gym's log as far as it came.
        if (gone > 0)
        {
            db.GymLog.Add(Entry($"{gone} in section {sectionId}"));
            await db.SaveChangesAsync(ct);

            // Their votes are gone: a grade that nobody disputes any more has no discussion.
            await GradeDisputeThreads.LapseAsync(db, [.. votes.Select(v => v.BoulderId).Distinct()], ct);
            await db.SaveChangesAsync(ct);
        }

        var videos = await DeleteVideosAsync(db, clips, count => Entry($"{count} videos in section {sectionId}"), ct);
        return gone + videos;

        GymLogEntry Entry(string details) =>
            new() { GymId = gymId, ActorId = admin, SubjectUserId = userId, Type = GymLogType.ContentTakenDown, Details = details };
    }

    // In bulk, as the clip's own delete does. The lock on sections does not see that, but the section was opened for managing.
    private async Task<int> DeleteVideosAsync(BlocwerkDbContext db, IQueryable<BetaVideo> clips, Func<int, GymLogEntry> entry, CancellationToken ct)
    {
        IReadOnlyList<BetaVideoFiles> files;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            files = await BetaVideoDeletion.DeleteRowsAsync(db, clips, announce: true, logger, ct);
            if (files.Count == 0)
            {
                return 0;
            }

            db.GymLog.Add(entry(files.Count));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        BetaVideoDeletion.DeleteFiles(videoStorage, files, logger);
        return files.Count;
    }
}
