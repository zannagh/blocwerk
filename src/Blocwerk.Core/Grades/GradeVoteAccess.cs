// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Grades;

/// <summary>Who reads and who writes where a boulder's grade is voted on and discussed: the same people for both.</summary>
internal static class GradeVoteAccess
{
    /// <summary>What a person may do with a boulder's grade votes.</summary>
    /// <param name="InSection">The boulder is in a gym's section, open on the context.</param>
    /// <param name="MayWrite">They may vote (and speak): not a read-only guest, and the boulder is still up.</param>
    public sealed record Standing(bool InSection, bool MayWrite);

    /// <summary>Opens the boulder's section where it is in one, and says what the person may do.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="boulder">The boulder.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Null for anybody who may not read the votes.</returns>
    public static async Task<Standing?> OpenAsync(BlocwerkDbContext db, Boulder boulder, Guid userId, CancellationToken ct)
    {
        var inSection = await GymClimberAccess.OpenForBoulderAsync(db, boulder.Id, userId, SectionAccess.Read, ct);
        if (!inSection && !await GradeDeciders.BelongsAsync(db, boulder.WallId, userId, ct))
        {
            return null;
        }

        // Who can log can vote: a member, one of the people who run the wall's gym, who need no member row, and in a gym's
        // section whoever may take part there.
        var mayWrite = boulder.TakenDown is null && (await db.WallMembers.AnyAsync(m => m.WallId == boulder.WallId && m.UserId == userId && m.Role != WallRole.Guest, ct)
            || await GymWallAccess.RoleAsync(db, boulder.WallId, userId, ct) is not null
            || await GymClimberAccess.OpenAsync(db, boulder.WallId, userId, SectionAccess.TakePart, ct));
        return new Standing(inSection, mayWrite);
    }
}
