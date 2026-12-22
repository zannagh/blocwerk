// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What a section's list leaves out, what a name can't be, and how many boulders stand there at most.</summary>
public sealed class SectionBoulderLimitsTests
{
    [Fact]
    public async Task AFullSection_TakesNoMore_NeitherNewNorBroughtBack()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        await service.ArchiveAsync(w.BoulderId);
        await using (var db = h.CreateContext())
        {
            db.Boulders.AddRange(Enumerable.Range(0, SectionBoulderService.MaxStanding)
                .Select(i => new Boulder { WallId = w.SectionId, Name = $"Number {i}", CreatedByUserId = w.Moderator.Id }));
            await db.SaveChangesAsync();
        }

        await RefusedAsync(() => service.AddAsync(w.SectionId, new SectionBoulderInput("6A", "red")));
        await RefusedAsync(() => service.BringBackAsync(w.BoulderId));

        await service.ArchiveAsync((await service.ListAsync(w.SectionId))!.Boulders[0].Id);
        await service.BringBackAsync(w.BoulderId);
        Assert.Contains((await service.ListAsync(w.SectionId))!.Boulders, b => b.Id == w.BoulderId);
    }

    [Fact]
    public async Task ADraft_IsInNoList()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Boulders.Add(new Boulder { WallId = w.SectionId, Name = "Nearly done", CreatedByUserId = w.Moderator.Id, IsDraft = true });
            await db.SaveChangesAsync();
        }

        var list = (await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).ListAsync(w.SectionId))!;
        Assert.Equal([w.BoulderId], list.Boulders.Select(b => b.Id));
    }

    [Fact]
    public async Task ARefusedWord_IsInNoNameAndNoRule()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        foreach (var input in new[] { new SectionBoulderInput("6A", "red", Name: "what a slut move"), new SectionBoulderInput("6A", "red", Rule: "what a slut move") })
        {
            var refused = await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.SectionId, input));
            Assert.Equal(ProhibitedWordList.Message, refused.Message);
        }
    }

    private static async Task RefusedAsync(Func<Task> act) =>
        Assert.Equal(SectionBoulderService.FullMessage, (await Assert.ThrowsAsync<UserFacingException>(act)).Message);
}
