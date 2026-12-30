// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A closed section is for the gym's team: nobody else opens it or its boulders, by a link either.</summary>
public sealed class GymSectionTeamOnlyTests
{
    [Theory]
    [InlineData("climber", false)]
    [InlineData("app admin", false)]
    [InlineData("visitor", false)]
    [InlineData("moderator", true)]
    [InlineData("owner", true)]
    public async Task AClosedSection_AndItsBoulders_AreForTheTeam(string who, bool may)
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

    private static async Task<bool> OpensAsync(WallTestHarness h, SectionWorld w, Guid userId)
    {
        await using var db = h.CreateContext();
        db.CurrentUserId = userId;
        return await GymClimberAccess.OpenAsync(db, w.SectionId, userId, SectionAccess.Read);
    }
}
