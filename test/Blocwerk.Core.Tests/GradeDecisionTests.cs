// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A boulder's setters decide on its grade, nobody else; the wall's admins only when no setter is left, and never on their
/// own proposal. The deciders hear of every new opinion (the notice itself goes out once a day), and setters of a person's first send only.
/// </summary>
public sealed class GradeDecisionTests
{
    private readonly IPushNotificationService push = Substitute.For<IPushNotificationService>();

    [Fact]
    public async Task ASetterDecides_AndAWallAdminWhoDidNotSetIt_DoesNot()
    {
        using var h = new WallTestHarness();
        var (boulderId, setter, climber) = await SeedAsync(h);
        var proposal = await As(h, climber).ProposeGradeAsync(boulderId, "6C");

        // The owner administers the wall, and is no setter of this boulder.
        Assert.False(await As(h, h.Owner).CanDecideGradeAsync(boulderId));
        var accept = await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, h.Owner).AcceptGradeProposalAsync(proposal.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, h.Owner).RejectGradeProposalAsync(proposal.Id));
        Assert.Equal(BoulderService.GradeDecisionMessage, accept.Message);
        Assert.False(await As(h, climber).CanDecideGradeAsync(boulderId));

        Assert.True(await As(h, setter).CanDecideGradeAsync(boulderId));
        await As(h, setter).AcceptGradeProposalAsync(proposal.Id);
        Assert.Equal("6C", await GradeAsync(h, boulderId));
    }

    [Theory]
    [InlineData("left")]
    [InlineData("deleted")]
    [InlineData("suspended")]
    [InlineData("guest")]
    public async Task WithNoSetterLeft_AWallAdminDecides_ButNotOnTheirOwnProposal(string how)
    {
        using var h = new WallTestHarness();
        var (boulderId, setter, climber) = await SeedAsync(h);
        await LoseAsync(h, setter, how);

        var own = await As(h, h.Owner).ProposeGradeAsync(boulderId, "7A");
        Assert.False(own.IsResolved);
        Assert.False(await As(h, h.Owner).CanDecideGradeAsync(boulderId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, h.Owner).AcceptGradeProposalAsync(own.Id));

        var other = await As(h, climber).ProposeGradeAsync(boulderId, "6C");
        Assert.True(await As(h, h.Owner).CanDecideGradeAsync(boulderId));
        await As(h, h.Owner).RejectGradeProposalAsync(other.Id);
        Assert.Equal("6B", await GradeAsync(h, boulderId));
    }

    [Fact]
    public async Task ACoSettersProposal_ChangesTheGradeAtOnce_AndSettlesTheOpenOne()
    {
        using var h = new WallTestHarness();
        var (boulderId, _, climber) = await SeedAsync(h);
        var coSetter = await h.AddMemberAsync("cosetter", WallRole.Member);
        await using (var db = h.CreateContext())
        {
            db.BoulderSetters.Add(new BoulderSetter { BoulderId = boulderId, UserId = coSetter.Id });
            await db.SaveChangesAsync();
        }

        await As(h, climber).ProposeGradeAsync(boulderId, "6C");
        push.ClearReceivedCalls();

        // The wall's rule on grades holds for a setter as well.
        await Assert.ThrowsAsync<UserFacingException>(() => As(h, coSetter).ProposeGradeAsync(boulderId, "6B/6B+"));
        Assert.True((await As(h, coSetter).ProposeGradeAsync(boulderId, "6B+")).IsResolved);

        Assert.Equal("6B+", await GradeAsync(h, boulderId));
        Assert.Null(await h.BoulderService.GetActiveProposalAsync(boulderId));
        await push.DidNotReceiveWithAnyArgs().NotifyGradeProposalAsync(default, default, default!);
    }

    [Fact]
    public async Task AProposalIsAnnounced_OncePerOpinion()
    {
        using var h = new WallTestHarness();
        var (boulderId, _, climber) = await SeedAsync(h);

        await As(h, climber).ProposeGradeAsync(boulderId, "6C");
        await As(h, climber).ProposeGradeAsync(boulderId, "6C");
        await As(h, climber).ProposeGradeAsync(boulderId, "7A");

        await push.Received(1).NotifyGradeProposalAsync(boulderId, climber.Id, "6C");
        await push.Received(1).NotifyGradeProposalAsync(boulderId, climber.Id, "7A");
    }

    [Fact]
    public async Task TheNotice_GoesToTheSetters_AndToTheAdminsWhenNoneIsLeft()
    {
        using var h = new WallTestHarness();
        var (boulderId, setter, climber) = await SeedAsync(h);
        await using var db = h.CreateContext();

        Assert.Equal([setter.Id], await PushNotificationService.GradeProposalRecipientsAsync(db, h.WallId, boulderId, climber.Id));

        await LoseAsync(h, setter, "left");
        Assert.Equal([h.Owner.Id], await PushNotificationService.GradeProposalRecipientsAsync(db, h.WallId, boulderId, climber.Id));

        db.UserBlocks.Add(new UserBlock { BlockerId = h.Owner.Id, BlockedId = climber.Id });
        await db.SaveChangesAsync();
        Assert.Empty(await PushNotificationService.GradeProposalRecipientsAsync(db, h.WallId, boulderId, climber.Id));
    }

    [Fact]
    public async Task OnlyAPersonsFirstSendOrFlash_IsAnnounced()
    {
        using var h = new WallTestHarness();
        var (boulderId, _, climber) = await SeedAsync(h);
        var second = await h.AddMemberAsync("second", WallRole.Member);
        var now = DateTimeOffset.UtcNow;

        await LogAsync(h, climber, boulderId, AttemptType.Attempt, now.AddHours(-3));
        await LogAsync(h, climber, boulderId, AttemptType.Send, now.AddHours(-2));
        await LogAsync(h, climber, boulderId, AttemptType.Send, now.AddHours(-1));
        await LogAsync(h, climber, boulderId, AttemptType.Flash, now);
        await LogAsync(h, second, boulderId, AttemptType.Flash, now);

        await push.Received(1).NotifyAscentAsync(boulderId, climber.Id, false);
        await push.DidNotReceive().NotifyAscentAsync(boulderId, climber.Id, true);
        await push.Received(1).NotifyAscentAsync(boulderId, second.Id, true);
    }

    [Fact]
    public void AnAscentDeletedAndLoggedAgain_IsRememberedForADay()
    {
        var clock = new MutableTestClock(DateTimeOffset.UtcNow);
        var memory = new AscentNoticeMemory(clock);
        var (boulder, person) = (Guid.NewGuid(), Guid.NewGuid());

        Assert.True(memory.TryClaim(boulder, person));
        Assert.False(memory.TryClaim(boulder, person));
        Assert.True(memory.TryClaim(boulder, Guid.NewGuid()));
        Assert.True(memory.TryClaim(Guid.NewGuid(), person));

        clock.Advance(AscentNoticeMemory.Window);
        Assert.True(memory.TryClaim(boulder, person));
    }

    private static async Task LoseAsync(WallTestHarness h, User setter, string how)
    {
        await using var db = h.CreateContext();
        var member = db.WallMembers.IgnoreQueryFilters().Where(m => m.UserId == setter.Id);
        var user = db.Users.IgnoreQueryFilters().Where(u => u.Id == setter.Id);
        _ = how switch
        {
            "left" => await member.ExecuteDeleteAsync(),
            "guest" => await member.ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, WallRole.Guest)),
            "deleted" => await user.ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow)),
            _ => await user.ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow)),
        };
    }

    private static async Task<string?> GradeAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        return (await db.Boulders.AsNoTracking().SingleAsync(b => b.Id == boulderId)).Grade;
    }

    // A 6B set by a plain member, on a wall whose owner is an admin; and a climber.
    private static async Task<(Guid BoulderId, User Setter, User Climber)> SeedAsync(WallTestHarness h)
    {
        var holds = await h.SeedWallAsync(holdCount: 1);
        var setter = await h.AddMemberAsync("setter", WallRole.Member);
        var climber = await h.AddMemberAsync("climber", WallRole.Member);
        h.ActingUser = setter;
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Slab King", "6B", [new BoulderHoldInput(holds[0].Id)]);
        await using var db = h.CreateContext();
        db.Attempts.AddRange(new[] { climber, h.Owner }.Select(u => new Attempt { BoulderId = boulder.Id, UserId = u.Id, Type = AttemptType.Attempt }));
        await db.SaveChangesAsync();
        return (boulder.Id, setter, climber);
    }

    private BoulderService As(WallTestHarness h, User user)
    {
        h.ActingUser = user;
        return new BoulderService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<BoulderService>.Instance, pushNotificationService: push);
    }

    private Task LogAsync(WallTestHarness h, User user, Guid boulderId, AttemptType type, DateTimeOffset at)
    {
        h.ActingUser = user;
        return new AttemptService(h.DbContextFactory, h.CurrentUser, NullLogger<AttemptService>.Instance, push).LogAttemptAsync(boulderId, type, timestamp: at);
    }
}
