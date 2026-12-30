// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>What a preview says beside the grades that move.</summary>
public sealed partial class GymGradeLevelService
{
    // Opening or closing the top changes what votes are worth without moving a grade: rough boulders there that have votes.
    private static async Task<List<GradeLevelChange>> OpenTopChangesAsync(
        BlocwerkDbContext db, Guid gymId, IReadOnlyList<GradeLevelRow> rows, CancellationToken ct)
    {
        var stored = await Levels(db, gymId).AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.To == null, ct);
        var ids = rows.Where(r => r.Id is { } id && stored.TryGetValue(id, out var open) && open != (r.To == null))
            .Select(r => r.Id!.Value)
            .ToList();
        var grades = await GradeLevelMoves.SectionBoulders(db, gymId)
            .Where(b => !b.IsArchived && !b.GradeIsExact && b.Grade != null && b.GradeLevelId != null && ids.Contains(b.GradeLevelId.Value))
            .Where(b => db.GradeVotes.Any(v => v.BoulderId == b.Id))
            .Select(b => b.Grade!)
            .ToListAsync(ct);
        return grades.GroupBy(g => g).Select(g => new GradeLevelChange(g.Key, g.Key, g.Count())).ToList();
    }
}
