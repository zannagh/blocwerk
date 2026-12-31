// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <summary>The disputed grades the viewer may decide today, by the same rule as the boulder page.</summary>
internal static class AttentionDisputes
{
    public static async Task<IReadOnlyList<(Guid BoulderId, int Lap, GradeVoteTally Tally)>> DecidableAsync(
        BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var ids = await AttentionWaiting.VotedBoulders(db, userId).ToListAsync(ct);
        if (ids.Count == 0)
        {
            return [];
        }

        var disputed = (await GradeVoteQuery.CountedAsync(db, ids, undecidedOnly: true, ct))
            .GroupBy(v => (v.BoulderId, v.Lap))
            .Select(g => (g.Key.BoulderId, g.Key.Lap, Tally: new GradeVoteTally(g.First().SetGrade, [.. g])))
            .Where(d => d.Tally.IsDisputed)
            .ToList();
        if (disputed.Count == 0)
        {
            return [];
        }

        var setters = await GradeDeciders.SettersOfAsync(db, disputed.Select(d => d.BoulderId).Distinct().ToList());
        var administered = await WallAdminGuard.AdministeredWalls(db, userId).ToListAsync(ct);
        var found = new List<(Guid, int, GradeVoteTally)>();
        foreach (var (boulderId, lap, tally) in disputed)
        {
            var (wallId, theirs) = setters[boulderId];
            var asked = tally.Votes.Any(v => v.Disagrees && v.UserId != userId) && administered.Contains(wallId);
            if (GradeDeciders.Decides(theirs, userId, asked))
            {
                found.Add((boulderId, lap, tally));
            }
        }

        return found;
    }
}
