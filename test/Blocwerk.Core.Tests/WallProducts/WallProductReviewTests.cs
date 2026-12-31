// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Tests.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using System.Data.Common;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>What an adversarial review found: ids, twins, rejected products, merges under way and the picture's hash.</summary>
public sealed class WallProductReviewTests
{
    [Fact]
    public async Task ARemovedId_IsNotGivenToANewHold_ThatHasTheSharedSetsName()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Set(new(A, "Small"), new(B, "B")));
        await s.ChangeAsync(s.H.WallId, Set(new HoldSetMember(B, "B")), confirmed: 1);

        var view = await s.ChangeAsync(s.H.WallId, Set(new(B, "B"), new(Guid.Empty, "A")));

        Assert.DoesNotContain(A, view.SetMembers.Select(m => m.Id));
    }

    [Fact]
    public void LinkedHoldsOfTwoProducts_DoNotExchangeMemberAndMount()
    {
        var first = new Hold { HoldProductId = Guid.NewGuid(), SetMemberId = A, Mount = HoldMounts.Bolt };
        var twin = new Hold { HoldProductId = Guid.NewGuid(), SetMemberId = B, Mount = HoldMounts.Screw };
        var before = first.Clone();
        first.SetMemberId = B;
        first.Mount = HoldMounts.Screw;
        first.Mount = HoldMounts.Bolt;

        HoldPropertySync.CopyChangedMounting(before, first, twin);

        Assert.Equal((B, HoldMounts.Screw), (twin.SetMemberId, twin.Mount));
    }

    [Fact]
    public void WhenProductSyncReplacesAProduct_TheOldMemberAndMountGo()
    {
        var product = Guid.NewGuid();
        var first = new Hold { HoldProductId = product };
        var twin = new Hold { HoldProductId = Guid.NewGuid(), SetMemberId = B, Mount = HoldMounts.Screw };

        LinkedHoldSyncRules.Apply([first, twin], new HoldSyncReport());

        Assert.Equal((product, null, null), (twin.HoldProductId, twin.SetMemberId, twin.Mount));
    }

    [Fact]
    public async Task ARejectedProduct_ShowsNoLinkOrPicture_OnTheWallItWasAddedOn()
    {
        using var s = await WallProductScene.CreateAsync();
        var (product, sha) = await NewProductAsync(s, HoldApproval.Rejected);

        var view = (await s.Walls().GetAsync(s.H.WallId, product))!;

        Assert.Equal((null, null), (view.BuyUrl, view.WallImageSha));
        Assert.Null(await s.Walls().PictureAsync(s.H.WallId, product, sha, null));
    }

    [Fact]
    public async Task ACreatorWhoMayNoLongerEditTheWall_CannotChangeWhatItShows()
    {
        using var s = await WallProductScene.CreateAsync();
        var owner = s.H.ActingUser;
        var creator = await s.H.AddMemberAsync("setter", WallRole.Moderator);
        s.H.ActingUser = creator;
        var products = HoldProductServiceTests.Service(s.H);
        var added = await products.EnsureAsync(s.H.WallId, "Euro Holds", "Jug");
        await using (var db = s.H.CreateContext())
        {
            (await db.WallMembers.SingleAsync(m => m.UserId == creator.Id)).Role = WallRole.Member;
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => products.UpdateAsync(added.Id, "Jug", "https://late.example/"));
        s.H.ActingUser = owner;
    }

    [Fact]
    public async Task AProductMergedWhileTheWallEditWasOnItsWay_IsNotWrittenTo()
    {
        using var s = await WallProductScene.CreateAsync();
        var (other, _) = await NewProductAsync(s, HoldApproval.Approved);
        var merge = new BeforeTransaction(async () =>
        {
            await using var db = s.H.DbContextFactory.CreateDbContext();
            db.CurrentUserId = Guid.Empty;
            (await db.HoldProducts.SingleAsync(p => p.Id == s.ProductId)).MergedIntoId = other;
            await db.SaveChangesAsync();
        });
        var factory = new InterceptedFactory(((TestDbContextFactory)s.H.DbContextFactory).ConnectionString, merge);
        var service = new WallHoldProductService(
            factory, s.H.CurrentUser, Substitute.For<Abstractions.IKioskContext>(), NullLogger<WallHoldProductService>.Instance);

        await Assert.ThrowsAsync<UserFacingException>(() => service.UpdateAsync(s.H.WallId, s.ProductId, Link("https://ours.example/"), null));

        await using var after = s.H.DbContextFactory.CreateDbContext();
        Assert.False(await after.WallHoldProducts.AnyAsync());
    }

    [Fact]
    public async Task ImageSha_StaysWhatThePlainAddressServes_AndTheWallsPictureHasItsOwnName()
    {
        using var s = await WallProductScene.CreateAsync();
        var view = await s.ChangeAsync(s.H.WallId, new WallProductEdit { Image = FieldUpdate<byte[]?>.Set(Picture(SkiaSharp.SKColors.Red)) });

        Assert.Null(view.ImageSha);
        Assert.NotNull(view.WallImageSha);
    }

    // A second product added on the wall, with a link and a picture, in the given state.
    private static async Task<(Guid Id, string Sha)> NewProductAsync(WallProductScene s, HoldApproval approval)
    {
        var added = await HoldProductServiceTests.Service(s.H).EnsureAsync(s.H.WallId, "Euro Holds", "Sloper");
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        var row = await db.HoldProducts.SingleAsync(p => p.Id == added.Id);
        (row.Approval, row.BuyUrl, row.Image, row.ImageContentType) = (approval, "https://new.example/", Picture(SkiaSharp.SKColors.Blue), "image/jpeg");
        await db.SaveChangesAsync();
        return (added.Id, Convert.ToHexStringLower(row.ImageSha256!));
    }

    private sealed class BeforeTransaction(Func<Task> act) : DbTransactionInterceptor
    {
        private Func<Task>? pending = act;

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref pending, null) is { } once)
            {
                await once();
            }

            return result;
        }
    }
}
