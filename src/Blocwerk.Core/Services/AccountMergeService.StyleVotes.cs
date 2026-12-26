// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>Votes on boulders' styles in a merge.</summary>
public partial class AccountMergeService
{
    // One row per person and boulder: where both voted, the target's stays and takes the source's as far as there is room.
    private static async Task MoveStyleVotesAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var votes = await db.BoulderStyleVotes.IgnoreQueryFilters().Where(v => v.UserId == sourceUserId || v.UserId == targetUserId).ToListAsync();
        var kept = votes.Where(v => v.UserId == targetUserId).ToDictionary(v => v.BoulderId);
        foreach (var vote in votes.Where(v => v.UserId == sourceUserId))
        {
            if (!kept.TryGetValue(vote.BoulderId, out var own))
            {
                vote.UserId = targetUserId;
                continue;
            }

            var joined = new SectionStyleChoice(own.Styles, own.HoldTypes).Join(new SectionStyleChoice(vote.Styles, vote.HoldTypes));
            (own.Styles, own.HoldTypes) = (joined.Styles, joined.HoldTypes);
            db.BoulderStyleVotes.Remove(vote);
        }

        await db.SaveChangesAsync();
    }
}
