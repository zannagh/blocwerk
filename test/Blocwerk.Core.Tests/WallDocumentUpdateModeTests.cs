// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Contracts.Feed;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Update mode in the wall document, so the offline client and the app can hide the wall as the web does: the flag and
/// the enabling admin's id, the id only while update mode is on, rebuilt on the wall's <c>wall.updated</c> row.
/// </summary>
public sealed class WallDocumentUpdateModeTests
{
    [Fact]
    public async Task UpdateMode_CarriesTheEnablingAdmin_ForMembersAndShareLinksAlike()
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await SetAsync(f, on: true, by: f.Setter.Id);

        f.Caller = f.Member;
        var member = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);
        f.Caller = null;
        var shared = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall, DataDocumentFixture.ShareToken);

        Assert.All(new[] { member, shared }, d =>
        {
            Assert.True(d.UnderMaintenance);
            Assert.Equal(f.Setter.Id, d.MaintenanceByUserId);
        });
    }

    [Fact]
    public async Task OutOfUpdateMode_TheDocumentNamesNobody_EvenWithAStaleAdminLeftOnTheWall()
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        await SetAsync(f, on: false, by: f.Setter.Id);
        f.Caller = f.Member;

        var doc = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);

        Assert.False(doc.UnderMaintenance);
        Assert.Null(doc.MaintenanceByUserId);
    }

    [Fact]
    public async Task TurningItOn_RebuildsTheCachedDocument_OnTheWallsRow()
    {
        using var f = new DataDocumentFixture();
        await f.SeedAsync();
        f.Caller = f.Member;
        Assert.False((await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall)).UnderMaintenance);

        await SetAsync(f, on: true, by: f.Harness.Owner.Id);
        await f.AddFeedRowAsync(FeedKinds.WallUpdated);
        var doc = await f.DocumentAsync<WallDocument>(DataDocumentKinds.Wall);

        Assert.True(doc.UnderMaintenance);
        Assert.Equal(f.Harness.Owner.Id, doc.MaintenanceByUserId);
    }

    private static async Task SetAsync(DataDocumentFixture f, bool on, Guid by)
    {
        await using var db = f.Harness.CreateContext();
        var wall = await db.Walls.FindAsync(f.WallId);
        wall!.UnderMaintenance = on;
        wall.MaintenanceByUserId = by;
        await db.SaveChangesAsync();
    }
}
