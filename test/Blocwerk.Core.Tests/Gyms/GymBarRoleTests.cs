// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A role in the gym and a bar from it do not go together: the role ends the bar, and nobody of the gym has their things taken down.</summary>
public sealed class GymBarRoleTests
{
    [Fact]
    public async Task AcceptingAnInvitation_EndsTheBar()
    {
        using var h = new WallTestHarness();
        var (w, barred) = await BarredAsync(h);
        var token = (await GymKit.ServiceAs(h, w.Owner).InviteAsync(w.GymId, GymRole.Moderator)).Token;
        Assert.Equal((true, 0), await StateAsync(h, barred));

        await GymKit.ServiceAs(h, barred).AcceptInvitationAsync(token);

        Assert.Equal((false, 1), await StateAsync(h, barred));
    }

    [Fact]
    public async Task HandingTheGymOver_EndsTheBar()
    {
        using var h = new WallTestHarness();
        var (w, barred) = await BarredAsync(h);
        var root = await GymKit.AccountAsync(h, "root", appAdmin: true);

        await GymKit.ServiceAs(h, root).HandOverAsync(w.GymId, barred.Id);

        Assert.Equal((false, 1), await StateAsync(h, barred));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MergingWithAnAccountThatHasARole_EndsTheBar(bool barredStays)
    {
        using var h = new WallTestHarness();
        var (w, barred) = await BarredAsync(h);
        var (source, target) = barredStays ? (w.Moderator, barred) : (barred, w.Moderator);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        Assert.Equal((false, 1), await StateAsync(h, target));
        await using var db = h.CreateContext();
        Assert.Equal(GymRole.Moderator, (await db.GymMembers.IgnoreQueryFilters().SingleAsync(m => m.GymId == w.GymId && m.UserId == target.Id)).Role);
    }

    [Fact]
    public async Task WhoHasARole_KeepsWhatTheyAdded_AlsoWithABarLeftOver()
    {
        using var h = new WallTestHarness();
        var (w, barred) = await BarredAsync(h);
        Guid bar;
        await using (var db = h.CreateContext())
        {
            // Past the services, as a role given at the same moment would leave it.
            db.GymMembers.Add(new GymMember { GymId = w.GymId, UserId = barred.Id, Role = GymRole.Moderator });
            await db.SaveChangesAsync();
            bar = (await db.GymBars.IgnoreQueryFilters().SingleAsync()).Id;
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymBarTests.BarsAs(h, w.Owner).TakeDownAsync(w.GymId, bar));

        Assert.Equal(GymBarService.HasRoleMessage, refused.Message);
        await using var after = h.CreateContext();
        Assert.True(await after.BoulderComments.IgnoreQueryFilters().AnyAsync(c => c.UserId == barred.Id));
    }

    private static async Task<(SectionWorld World, User Barred)> BarredAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var barred = await GymKit.AccountAsync(h, "barred");
        await new ClimberKit(h, barred).Comments.AddCommentAsync(w.BoulderId, "Mine");
        await GymBarTests.BarAsync(h, w, barred);
        return (w, barred);
    }

    private static async Task<(bool Barred, int Lifted)> StateAsync(WallTestHarness h, User who)
    {
        await using var db = h.CreateContext();
        return (await db.GymBars.IgnoreQueryFilters().AnyAsync(b => b.UserId == who.Id),
            await db.GymLog.CountAsync(e => e.Type == GymLogType.BarLifted && e.SubjectUserId == who.Id));
    }
}
