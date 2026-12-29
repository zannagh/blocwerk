// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Grades between two neighbours ("6A/6A+") in a gym's sections, which all take them without a switch.</summary>
public sealed class SectionInBetweenGradeTests
{
    private static readonly SectionBoulderInput Red = new("6A/6A+", "red");

    [Theory]
    [InlineData("6A/6A+", "6A/6A+")]
    [InlineData("V2/3", "6A/6A+")]
    public async Task ASection_TakesAGradeInBetween_OfEitherScale(string picked, string stored)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);

        var added = await service.AddAsync(w.SectionId, Red with { Grade = picked });
        var edited = await service.EditAsync(w.BoulderId, Red with { Grade = picked });

        Assert.Equal((stored, stored), (added.Grade, edited.Grade));
    }

    [Fact]
    public async Task AnAppThatOnlyRenames_AndSendsWhatItShows_KeepsTheGradeInBetween()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var added = await service.AddAsync(w.SectionId, Red with { Grade = "5+/6A" });

        var edited = await service.EditAsync(added.Id, Red with { Grade = "V2", Name = "Dach" });

        Assert.Equal(("Dach", "5+/6A"), (edited.Name, edited.Grade));
    }

    [Theory]
    [InlineData("6A")]
    [InlineData("6A+")]
    [InlineData("6A/6A+")]
    [InlineData("V2/3")]
    public async Task SimilarOnes_FindItByBothNeighbours(string asked)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var between = (await service.AddAsync(w.SectionId, Red)).Id;

        Assert.Contains(between, (await service.SimilarAsync(w.SectionId, asked, "red")).Select(b => b.Id));
    }

    [Fact]
    public async Task AClimber_MayVoteForAGradeInBetween()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).EditAsync(w.BoulderId, Red with { Grade = "6A" });
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            db.Attempts.Add(new Attempt { BoulderId = w.BoulderId, UserId = climber.Id, Type = AttemptType.Send });
            await db.SaveChangesAsync();
        }

        h.ActingUser = climber;
        var votes = new GradeVoteService(h.DbContextFactory, h.CurrentUser, NullLogger.Instance);
        await votes.CastAsync(w.BoulderId, 1, "6A/6A+", seen: null);

        var block = (await votes.GetAsync(w.BoulderId)).Single();
        Assert.Equal(("6A/6A+", "6A/6A+"), (block.Mine!.Grade, block.Above!.Grade));
    }
}
