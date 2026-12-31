// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Access that ends through the gym is pushed to the gym's walls at once (hidden, deleted, a maintainer removed), and
/// nobody is named a maintainer who hides from the caller.
/// </summary>
public sealed class GymRevocationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HidingOrDeletingAGym_AppendsWallUpdatedForItsWalls_AndDropsTheirPublicDocuments(bool delete)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);
        var (store, epoch) = (new DataDocumentStore(), Guid.NewGuid());
        store.Publish(Document(h.WallId, DocumentAudience.Public, epoch), epoch);
        store.Publish(Document(h.WallId, DocumentAudience.Members, epoch), epoch);
        var root = GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true), documents: store);
        var before = await RowsAsync(h, FeedKinds.WallUpdated);

        if (delete)
        {
            await GymKit.HideAsync(h, gymId);
        }

        await (delete ? root.DeleteAsync(gymId, "Blockhaus") : root.SetHiddenAsync(gymId, true));

        var row = Assert.Single((await RowsAsync(h, FeedKinds.WallUpdated)).Skip(before.Count));
        Assert.Equal((h.WallId, FeedAudience.Wall), (row.EntityId, row.Audience));
        Assert.Null(store.Current(h.WallId, DocumentAudience.Public, "wall"));
        Assert.NotNull(store.Current(h.WallId, DocumentAudience.Members, "wall"));
    }

    [Fact]
    public async Task RemovingAMaintainer_AppendsMemberChangedForThem_OnTheGymsWalls()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var moderator = await GymKit.AccountAsync(h, "mod");
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        await GymKit.PutWallIntoAsync(h, gymId);
        Assert.Empty(await RowsAsync(h, FeedKinds.MemberChanged, moderator.Id));

        await GymKit.ServiceAs(h, owner).RemoveMemberAsync(gymId, moderator.Id);

        var row = Assert.Single(await RowsAsync(h, FeedKinds.MemberChanged, moderator.Id));
        Assert.Equal((h.WallId, FeedAudience.Members), (row.WallId, row.Audience));
        await using var db = h.CreateContext();
        Assert.Null(await FeedViewers.ForUserAsync(db, h.WallId, moderator.Id));
    }

    [Fact]
    public async Task AMaintainerWhoWentHidden_IsNamedToAppAdminsOnly()
    {
        using var h = new WallTestHarness();
        var (later, root) = (await GymKit.AccountAsync(h, "later-hidden"), await GymKit.AccountAsync(h, "root", appAdmin: true));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (later, GymRole.Moderator));
        h.DbContextFactory.HiddenAccountIds = [later.Id];

        Assert.Equal(PlaceholderIdentity.DisplayName, (await GymKit.ServiceAs(h, owner).MembersAsync(gymId)).Single(m => m.UserId == later.Id).Name);
        Assert.Equal("later-hidden", (await GymKit.ServiceAs(h, root).MembersAsync(gymId)).Single(m => m.UserId == later.Id).Name);
        Assert.Equal("later-hidden", (await GymKit.ServiceAs(h, later).MembersAsync(gymId)).Single(m => m.UserId == later.Id).Name);
    }

    private static async Task<List<WallChange>> RowsAsync(WallTestHarness h, string kind, Guid? entityId = null)
    {
        await using var db = h.CreateContext();
        return (await db.WallChanges.Where(c => c.Kind == kind && (entityId == null || c.EntityId == entityId)).ToListAsync()).OrderBy(c => c.Seq).ToList();
    }

    private static StoredDataDocument Document(Guid wallId, DocumentAudience audience, Guid epoch)
    {
        var mark = new FeedCursor(epoch, new FeedPosition(null, 1));
        return new StoredDataDocument(wallId, audience, "wall", "aa", [1], [1], mark, mark, [], []);
    }
}
