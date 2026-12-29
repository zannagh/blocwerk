// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>Bringing a boulder back from the archive.</summary>
public sealed partial class SectionBoulderService
{
    /// <inheritdoc />
    public async Task BringBackAsync(Guid boulderId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);

        // Locked: a take-down at the same moment comes before or after this, and is never lost.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GradeVoteQuery.LockBoulderAsync(db, boulderId, ct);
        var boulder = await db.Boulders.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.Id == boulderId && b.Wall.Kind == WallKind.Section, ct);
        var runs = boulder is not null
            && await GymClimberAccess.OpenToChangeAsync(db, boulderId, user.Id, ct)
            && await db.Walls.Where(w => w.Id == boulder.WallId).Select(w => w.GymId).SingleAsync(ct) is { } gymId
            && await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct);
        var appAdmin = await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct);
        if (boulder is null || !SectionBoulders.MayBringBack(boulder, boulder.CreatedByUserId == user.Id, runs, appAdmin))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        if (!boulder.IsArchived)
        {
            return;
        }

        await EnsureNotFullAsync(db, boulder.WallId, ct);
        (boulder.IsArchived, boulder.ArchivedAt, boulder.TakenDown) = (false, null, null);
        var gym = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == boulder.WallId).Select(w => w.GymId!.Value).SingleAsync(ct);
        var moved = await SectionGrading.FollowAsync(db, gym, [boulder], ct);

        // An app admin needs no role in the gym, so nothing opened the section for them.
        db.GuestWritesAllowed = !runs;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await GradeDisputeThreads.LapseAsync(contexts, moved, CancellationToken.None);
        logger.LogInformation("Boulder {BoulderId} brought back by {UserId}", boulderId, user.Id);
    }
}
