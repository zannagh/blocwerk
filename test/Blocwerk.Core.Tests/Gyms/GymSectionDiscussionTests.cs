// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The grade discussion of a gym's section: who is seen in it, and who is kept out of it.</summary>
public sealed class GymSectionDiscussionTests
{
    [Fact]
    public async Task SomebodyWhoOnlyVotedAndWrote_IsKnownToTheOtherReaders()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (talker, reader) = (await GymKit.AccountAsync(h, "talker"), await GymKit.AccountAsync(h, "reader"));
        await PrepareAsync(h, w);
        await new ClimberKit(h, talker).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await GymSectionGradeTests.As(h, talker).CastAsync(w.BoulderId, 1, "6B", seen: null);
        await Discussions(h, talker).PostAsync(w.BoulderId, 1, "Harder.");

        foreach (var viewer in new[] { w.Moderator, reader })
        {
            await using var db = h.CreateContext();
            var people = await GuestPeopleQueries.LoadSectionAsync(db, w.SectionId, w.BoulderId, viewer.Id, default);
            Assert.Contains(people, p => p.Id == talker.Id && p.Name.Length > 0);

            // What the reader gets of the message itself: no id, and a name that is not the account's.
            var thread = await Discussions(h, viewer).GetAsync(w.BoulderId, 1);
            var message = Assert.Single(thread!.Messages);
            Assert.Equal(Guid.Empty, message.AuthorId);
            Assert.NotEqual(talker.DisplayName, message.AuthorName);
            Assert.DoesNotContain(talker.DisplayName, message.AuthorName, StringComparison.OrdinalIgnoreCase);
            Assert.NotEmpty(message.AuthorName);
        }
    }

    [Fact]
    public async Task TheEarlierRoundOfALapsedDispute_ReachesASectionReaderUnderTheMadeUpName()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (talker, reader) = (await GymKit.AccountAsync(h, "talker"), await GymKit.AccountAsync(h, "reader"));
        await PrepareAsync(h, w);
        await new ClimberKit(h, talker).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        var votes = GymSectionGradeTests.As(h, talker);
        await votes.CastAsync(w.BoulderId, 1, "6B", seen: null);
        await Discussions(h, talker).PostAsync(w.BoulderId, 1, "Harder.");
        await votes.WithdrawAsync(w.BoulderId, 1);
        await votes.CastAsync(w.BoulderId, 1, "6B", seen: null);

        var thread = await Discussions(h, reader).GetAsync(w.BoulderId, 1);
        var message = Assert.Single(thread!.Messages);
        Assert.True(message.IsEarlier);
        Assert.Equal(Guid.Empty, message.AuthorId);
        Assert.DoesNotContain(talker.DisplayName, message.AuthorName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SomebodyBarred_CannotWrite_ButTakingTheirVoteBackClosesTheTalk()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await PrepareAsync(h, w);
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await GymSectionGradeTests.As(h, climber).CastAsync(w.BoulderId, 1, "6B", seen: null);
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAnyAsync<Exception>(() => Discussions(h, climber).PostAsync(w.BoulderId, 1, "Let me in."));
        await GymSectionGradeTests.As(h, climber).WithdrawAsync(w.BoulderId, 1);

        await using var check = h.CreateContext();
        Assert.Equal(0, await check.GradeDiscussionMessages.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await check.GradeDiscussions.IgnoreQueryFilters().CountAsync(d => d.ResolvedAt == null));
    }

    private static async Task PrepareAsync(WallTestHarness h, SectionWorld w)
    {
        await using var db = h.CreateContext();
        await db.Boulders.Where(b => b.Id == w.BoulderId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "6A").SetProperty(b => b.CreatedByUserId, w.Owner.Id));
    }

    private static GradeDisputeThreadService Discussions(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GradeDisputeThreadService(h.DbContextFactory, current, NullLogger<GradeDisputeThreadService>.Instance);
    }
}
