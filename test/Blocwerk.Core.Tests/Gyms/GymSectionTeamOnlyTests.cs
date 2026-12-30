// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A closed section is for the gym's team, and for an app administrator to look into: nobody else opens it.</summary>
public sealed class GymSectionTeamOnlyTests
{
    [Theory]
    [InlineData("climber", false)]
    [InlineData("app admin", true)]
    [InlineData("visitor", false)]
    [InlineData("moderator", true)]
    [InlineData("owner", true)]
    public async Task AClosedSection_AndItsBoulders_AreOpenedByThoseOnly(string who, bool may)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        User? user = who switch
        {
            "climber" => await GymKit.AccountAsync(h, "climber"),
            "app admin" => await GymKit.AccountAsync(h, "root", appAdmin: true),
            "moderator" => w.Moderator,
            "owner" => w.Owner,
            _ => null,
        };
        var id = user?.Id ?? Guid.Empty;
        if (user is not null)
        {
            Assert.True(await OpensAsync(h, w, id));
        }

        await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(w.SectionId, true);

        Assert.Equal(may, await OpensAsync(h, w, id));
        await using var db = h.CreateContext();
        db.CurrentUserId = id;
        Assert.Equal(may, await GymClimberAccess.OpenForBoulderAsync(db, w.BoulderId, id, SectionAccess.Read));
    }

    [Fact]
    public async Task AnAppAdmin_LooksOnly_AndFindsItInNoList()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var root = await GymKit.AccountAsync(h, "root", appAdmin: true);
        await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(w.SectionId, true);
        await using var db = h.CreateContext();
        db.CurrentUserId = root.Id;

        Assert.False(await GymClimberAccess.OpenAsync(db, w.SectionId, root.Id, SectionAccess.TakePart));
        Assert.False(await GymClimberAccess.OpenAsync(db, w.SectionId, root.Id, SectionAccess.Manage));
        Assert.Empty(await SectionBoulderServiceTests.BouldersAs(h, root).SectionsAsync(w.GymId));
    }

    private static async Task<bool> OpensAsync(WallTestHarness h, SectionWorld w, Guid userId)
    {
        await using var db = h.CreateContext();
        db.CurrentUserId = userId;
        return await GymClimberAccess.OpenAsync(db, w.SectionId, userId, SectionAccess.Read);
    }
}
