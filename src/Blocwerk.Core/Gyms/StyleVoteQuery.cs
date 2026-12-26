// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Whose vote on a boulder's styles counts, the same for every reader: not deleted, suspended or hidden accounts, and only
/// with a log of the boulder, tries included, or having added it. What the gym named itself or hides is not listed.
/// </summary>
internal static class StyleVoteQuery
{
    /// <summary>The tags of every boulder in <paramref name="boulders"/>, with one read of the votes.</summary>
    /// <param name="db">Any context; its filters are ignored, so the answer does not depend on who asks.</param>
    /// <param name="boulders">The boulders with the gym's word.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task<Dictionary<Guid, SectionBoulderTags>> TagsAsync(
        BlocwerkDbContext db, IReadOnlyCollection<Boulder> boulders, CancellationToken ct = default)
    {
        if (boulders.Count == 0)
        {
            return [];
        }

        var ids = boulders.Select(b => b.Id).ToList();
        var hidden = db.HiddenAccountIds;
        var votes = (await db.BoulderStyleVotes.IgnoreQueryFilters().AsNoTracking()
                .Where(v => ids.Contains(v.BoulderId))
                .Where(v => v.UserId != GhostUser.Id && v.User.DeletedAt == null && v.User.SuspendedAt == null && !hidden.Contains(v.UserId))
                .Where(v => v.UserId == v.Boulder.CreatedByUserId || db.Attempts.Any(a => a.BoulderId == v.BoulderId && a.UserId == v.UserId))
                .Select(v => new { v.BoulderId, v.Styles, v.HoldTypes })
                .ToListAsync(ct))
            .ToLookup(v => v.BoulderId);

        return boulders.ToDictionary(b => b.Id, b => new SectionBoulderTags(
            b.Styles,
            b.HoldTypes,
            BoulderStyles.All.Where(s => !(b.Styles | b.HiddenStyles).HasFlag(s))
                .Select(s => new SectionStyleCount(s, votes[b.Id].Count(v => v.Styles.HasFlag(s))))
                .Where(c => c.Count > 0).OrderByDescending(c => c.Count).ToList(),
            BoulderHoldTypes.All.Where(t => !(b.HoldTypes | b.HiddenHoldTypes).HasFlag(t))
                .Select(t => new SectionHoldTypeCount(t, votes[b.Id].Count(v => v.HoldTypes.HasFlag(t))))
                .Where(c => c.Count > 0).OrderByDescending(c => c.Count).ToList()));
    }
}
