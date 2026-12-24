// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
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
        if (!await GymClimberAccess.OpenAsync(db, wallId, user.Id, SectionAccess.Read, ct)
            && !await GradeDeciders.SeesMarksAsync(db, wallId, user.Id, ct))
        {
            return [];
        }

        // Read through the wall filter, which keeps a kiosk acting as a member on its own wall.
        var wall = await db.Walls.AsNoTracking().Where(w => w.Id == wallId).Select(w => new { w.AllowInBetweenGrades }).FirstOrDefaultAsync(ct);
        return wall is null ? [] : (await GradeDisputes.LoadForWallAsync(db, wallId, ct)).CountedAs(wall.AllowInBetweenGrades);
    }
}
