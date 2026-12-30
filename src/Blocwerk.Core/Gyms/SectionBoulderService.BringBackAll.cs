// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>Undoing everything one person marked as gone.</summary>
public sealed partial class SectionBoulderService
{
    /// <summary>The answer when nobody is recorded for the boulder any more, or somebody who runs the gym archived it.</summary>
    public const string NobodyToUndoMessage = "This boulder is no longer gone because of a climber. Reload the page.";

    /// <inheritdoc />
    public async Task<SectionBringBack> BringBackAllAsync(Guid boulderId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);
        var found = await db.Boulders.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.Id == boulderId && b.Wall.Kind == WallKind.Section)
            .Select(b => new { Boulder = b, b.Wall.GymId }).FirstOrDefaultAsync(ct);
        if (found?.GymId is not { } gymId || !await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        if (await ClimberWhoArchivedAsync(db, found.Boulder, gymId, ct) is not { } climber)
        {
            throw new UserFacingException(NobodyToUndoMessage);
        }

        // One section after the other, each on its own context: a context opens one section.
        var since = Since(found.Boulder);
        var (back, left) = (0, 0);
        foreach (var section in await SectionArchiveLog.StillGoneAsync(db, gymId, climber, since, ct))
        {
            var here = await BringBackInAsync(gymId, section.Key, [.. section], climber, since, user.Id, ct);
            back += here;
            left += section.Count() - here;
        }

        logger.LogInformation("{Count} boulders user {ClimberId} had archived in gym {GymId} brought back by {UserId}", back, climber, gymId, user.Id);
        return new SectionBringBack(back, left);
    }

    private static async Task<int> GoneBySamePersonAsync(BlocwerkDbContext db, Boulder boulder, Guid gymId, CancellationToken ct) =>
        await ClimberWhoArchivedAsync(db, boulder, gymId, ct) is { } climber
            ? (await SectionArchiveLog.StillGoneAsync(db, gymId, climber, Since(boulder), ct)).Sum(s => s.Count())
            : 0;

    private static DateTimeOffset Since(Boulder boulder) => boulder.ArchivedAt!.Value - SectionArchiveLog.UndoneTogether;

    // Nobody for one the gym's own people archived: a tap here must not bring back all they ever put away.
    private static async Task<Guid?> ClimberWhoArchivedAsync(BlocwerkDbContext db, Boulder boulder, Guid gymId, CancellationToken ct) =>
        await SectionArchiveLog.ArchiverAsync(db, boulder, gymId, ct) is { } archiver
            && !await db.GymMembers.IgnoreQueryFilters().AnyAsync(m => m.GymId == gymId && m.UserId == archiver, ct)
                ? archiver
                : null;

    private async Task<int> BringBackInAsync(
        Guid gymId, Guid sectionId, IReadOnlyList<Guid> ids, Guid climber, DateTimeOffset since, Guid userId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        if (!await GymClimberAccess.OpenAsync(db, sectionId, userId, SectionAccess.Manage, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        return (await BringBackTogetherAsync(
            db,
            sectionId,
            ids,
            async () => [.. (await SectionArchiveLog.StillGoneAsync(db, gymId, climber, since, ct))[sectionId]],
            count => new GymLogEntry
            {
                GymId = gymId, ActorId = userId, SubjectUserId = climber, Type = GymLogType.BouldersBroughtBack, Details = $"{count} in section {sectionId}",
            },
            ct)).BroughtBack;
    }

    // As many of the boulders as the section has room for, in the order stillGone gives them, with one entry in the gym's log.
    // The context is opened for the section.
    private async Task<SectionBringBack> BringBackTogetherAsync(
        BlocwerkDbContext db,
        Guid sectionId,
        IReadOnlyList<Guid> ids,
        Func<Task<IReadOnlyList<Guid>>> stillGone,
        Func<int, GymLogEntry> entry,
        CancellationToken ct,
        Func<Task>? also = null)
    {
        // Locked in one order, then asked again: what was taken down or brought back in between is left as it is.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var id in ids.Order())
        {
            await GradeVoteQuery.LockBoulderAsync(db, id, ct);
        }

        var still = (await stillGone()).Where(ids.Contains).ToList();
        var room = MaxStanding - await db.Boulders.CountAsync(b => b.WallId == sectionId && !b.IsArchived, ct);
        var fitting = still.Take(Math.Max(room, 0)).ToList();
        if (fitting.Count == 0)
        {
            return new SectionBringBack(0, still.Count);
        }

        var returning = await db.Boulders.Where(b => fitting.Contains(b.Id)).ToListAsync(ct);
        returning.ForEach(b => (b.IsArchived, b.ArchivedAt) = (false, null));
        var gym = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == sectionId).Select(w => w.GymId!.Value).SingleAsync(ct);
        var moved = await SectionGrading.FollowAsync(db, gym, returning, ct);

        db.GymLog.Add(entry(fitting.Count));
        if (also is not null)
        {
            await also();
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await GradeDisputeThreads.LapseAsync(contexts, moved, CancellationToken.None);
        return new SectionBringBack(fitting.Count, still.Count - fitting.Count);
    }
}
