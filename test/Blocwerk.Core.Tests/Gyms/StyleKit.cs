// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Styles and hold types on the boulder of a <see cref="SectionWorld"/>.</summary>
internal static class StyleKit
{
    public static SectionStyleService StylesAs(WallTestHarness h, User who, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new SectionStyleService(h.DbContextFactory, current, kiosk);
    }

    public static async Task LogAsync(WallTestHarness h, Guid boulderId, User who, AttemptType type = AttemptType.Attempt)
    {
        await using var db = h.CreateContext();
        db.Attempts.Add(new Attempt { BoulderId = boulderId, UserId = who.Id, Type = type });
        await db.SaveChangesAsync();
    }

    /// <summary>A new account that logged the boulder and says this about it.</summary>
    public static async Task<User> VoterAsync(
        WallTestHarness h, SectionWorld w, string name, BoulderStyle styles, BoulderHoldType holdTypes = BoulderHoldType.None)
    {
        var who = await GymKit.AccountAsync(h, name);
        await LogAsync(h, w.BoulderId, who);
        await StylesAs(h, who).VoteAsync(w.BoulderId, styles, holdTypes);
        return who;
    }

    public static async Task<SectionBoulderDetail> ReadAsync(WallTestHarness h, SectionWorld w, User who) =>
        (await SectionBoulderServiceTests.BouldersAs(h, who).GetAsync(w.BoulderId))!;

    /// <summary>The voted ones as one line, "Power:2 Dynamic:1 | Crimp:1".</summary>
    public static string Voted(SectionBoulderTags tags) =>
        string.Join(' ', tags.VotedStyles.Select(v => $"{v.Style}:{v.Count}")) + " | "
        + string.Join(' ', tags.VotedHoldTypes.Select(v => $"{v.HoldType}:{v.Count}"));

    public static async Task<List<BoulderStyleVote>> RowsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.BoulderStyleVotes.IgnoreQueryFilters().AsNoTracking().ToListAsync();
    }
}
