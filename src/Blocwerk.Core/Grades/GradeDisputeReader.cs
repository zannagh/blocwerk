// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Grades;

/// <inheritdoc cref="IGradeDisputeReader"/>
/// <param name="contexts">The database.</param>
/// <param name="currentUser">Who asks.</param>
public sealed class GradeDisputeReader(IDbContextFactory<BlocwerkDbContext> contexts, ICurrentUserService currentUser) : IGradeDisputeReader
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<GradeDispute>> ForWallAsync(Guid wallId, CancellationToken ct = default)
    {
        if (await KioskBylines.UserOrNullAsync(currentUser) is not { } user)
        {
            return [];
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        var inSection = await GymClimberAccess.OpenAsync(db, wallId, user.Id, SectionAccess.Read, ct);
        if (!inSection && !await GradeDeciders.SeesMarksAsync(db, wallId, user.Id, ct))
        {
            return [];
        }

        // Read through the wall filter, which keeps a kiosk acting as a member on its own wall.
        var wall = await db.Walls.AsNoTracking().Where(w => w.Id == wallId).Select(w => new { w.GymId }).FirstOrDefaultAsync(ct);
        if (wall is null)
        {
            return [];
        }

        var inBetween = await db.Walls.Where(Wall.TakesInBetweenGrades).AnyAsync(w => w.Id == wallId, ct);
        var found = (await GradeDisputes.LoadForWallAsync(db, wallId, ct)).CountedAs(inBetween);
        return inSection ? await ListedOnlyAsync(db, found, wallId, wall.GymId!.Value, user.Id, ct) : found;
    }

    // A section's list hides drafts and what was taken down from most readers: their disputes are not named either.
    private static async Task<IReadOnlyList<GradeDispute>> ListedOnlyAsync(
        BlocwerkDbContext db, IReadOnlyList<GradeDispute> found, Guid sectionId, Guid gymId, Guid readerId, CancellationToken ct)
    {
        var runs = await GymClimberAccess.RunsGymAsync(db, gymId, readerId, ct);
        var listed = await SectionBoulderService.Listed(db.Boulders.AsNoTracking(), runs, readerId)
            .Where(b => b.WallId == sectionId)
            .Select(b => b.Id)
            .ToListAsync(ct);
        return found.Where(d => listed.Contains(d.BoulderId)).ToList();
    }
}
