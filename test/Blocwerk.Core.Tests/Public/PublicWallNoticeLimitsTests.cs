// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Who may close the notice for a person, and what a gym that comes back opens.</summary>
public sealed class PublicWallNoticeLimitsTests
{
    /// <summary>A script that presses the button has told nobody anything, and the moment would never move back.</summary>
    [Fact]
    public async Task ASessionOfAnApiKey_IsNotTold_AndCannotCloseTheNotice()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await NoticeKit.ToldAsync(w, w.Hidden, null);
        var script = NoticeKit.Service(w, w.Hidden, apiKeySession: true);

        Assert.Null(await script.CurrentAsync());
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => script.CloseAsync(DateTimeOffset.UtcNow));

        Assert.Equal((null, null), await NoticeKit.MomentsAsync(w));
        Assert.NotNull(await NoticeKit.Service(w, w.Hidden).CurrentAsync());
    }

    /// <summary>Its walls were private meanwhile, so it counts as made public anew: the limit moves and people are told.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AGymThatIsShownAgain_OpensItsWallsAnew_UnlessTheyWerePublicByThemselves(bool ownFlag)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var gym = new Gym { Name = "Gym", Address = "Street 1", OwnerId = h.Owner.Id, IsHidden = true };
        await using (var db = h.CreateContext())
        {
            db.Add(gym);
            await db.SaveChangesAsync();
            await db.Walls.Where(x => x.Id == h.WallId).ExecuteUpdateAsync(s => s.SetProperty(x => x.GymId, gym.Id));
        }

        await w.SetPublicAsync(ownFlag);
        await NoticeKit.ToldAsync(w, w.Hidden, DateTimeOffset.UtcNow.AddDays(-1));
        await using (var before = h.CreateContext())
        {
            await before.ActivityLog.ExecuteDeleteAsync();
        }

        await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)).SetHiddenAsync(gym.Id, false);

        await using var after = h.CreateContext();
        Assert.Equal(ownFlag ? 0 : 1, await after.ActivityLog.CountAsync(a => a.WallId == h.WallId && a.Type == ActivityType.WallMadePublic));
    }

    /// <summary>When the rule starts nobody has closed the notice, and their talk must not push everything else out.</summary>
    [Fact]
    public async Task ManyCommentsThatMayNotBeShown_DoNotEmptyTheActivity()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await NoticeKit.ToldAsync(w, w.Hidden, null);
        var now = DateTimeOffset.UtcNow;
        await using (var db = w.Harness.CreateContext())
        {
            db.Add(new ActivityLogEntry { WallId = w.Harness.WallId, BoulderId = w.BoulderId, UserId = w.Sharing.Id, Type = ActivityType.BoulderRevised, Timestamp = now.AddDays(-2) });
            db.AddRange(Enumerable.Range(1, 60).Select(i => new ActivityLogEntry
            {
                WallId = w.Harness.WallId, BoulderId = w.BoulderId, UserId = w.Hidden.Id, Type = ActivityType.CommentAdded, Timestamp = now.AddMinutes(-i),
            }));
            await db.SaveChangesAsync();
        }

        var page = (await GuestKit.Reader(w).ReadAsync(w.Harness.WallId))!;

        Assert.Contains(page.People.Activity, a => a.Type == ActivityType.BoulderRevised);
    }
}
