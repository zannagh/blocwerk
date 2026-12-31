// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Approval of shared products: what a non-admin adds waits; until approved only its creator and app admins see its
/// picture and link (another member, a guest, a share link, the holds document the offline client reads, the image
/// route); approve and reject; a creator's change to an approved product is a proposal.
/// </summary>
public sealed class HoldProductApprovalTests
{
    [Fact]
    public async Task AWaitingProduct_IsUsedByItsCreator_AndShownToOthersByNameOnly_AndNotOfferedToThem()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var (creator, product) = await WaitingProductAsync(h);

        var mine = await Service(h).GetAsync(product.Id);
        Assert.Equal((HoldApproval.Waiting, "https://example.com/jug"), (mine!.Approval, mine.BuyUrl));
        Assert.NotNull(mine.ImageSha);

        foreach (var role in new[] { WallRole.Member, WallRole.Guest, WallRole.Admin })
        {
            h.ActingUser = await h.AddMemberAsync($"{role}", role);
            var seen = await Service(h).GetAsync(product.Id);
            Assert.Equal(("Jug", (string?)null, (string?)null), (seen!.Name, seen.BuyUrl, seen.ImageSha));
            Assert.DoesNotContain(await Service(h).ListManufacturersAsync(), m => m.Id == product.ManufacturerId);
            Assert.Empty(await Service(h).ListProductsAsync(product.ManufacturerId));
        }

        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);
        Assert.Equal("https://example.com/jug", (await Service(h).GetAsync(product.Id))!.BuyUrl);
        Assert.NotNull(creator);
    }

    [Fact]
    public async Task NobodySignedIn_ATablet_AndTheHoldsDocument_GetNoPictureOrLink_UntilApproved()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var (_, product) = await WaitingProductAsync(h);
        await h.WallService.UpdateHoldAsync(hold.Id, new HoldEdit { X = hold.X, Y = hold.Y, Radius = hold.Radius, Product = FieldUpdate<Guid?>.Set(product.Id) });

        Assert.Null((await Anonymous(h).GetAsync(product.Id))!.BuyUrl);
        Assert.Null((await Service(h, kiosk: true).GetAsync(product.Id))!.ImageSha);
        // The wall it was added on shows its link and picture to everybody; the product routes stay closed.
        var listed = Assert.Single((await DocumentAsync(h)).Products!);
        Assert.Equal(("Jug", "https://example.com/jug"), (listed.Name, listed.BuyUrl));
        Assert.NotNull(listed.WallImageSha);

        await AsAdminAsync(h, a => DecideAsync(a, product.Id, approve: true));

        listed = Assert.Single((await DocumentAsync(h)).Products!);
        Assert.Equal("https://example.com/jug", listed.BuyUrl);
        Assert.NotNull(listed.ImageSha);
        Assert.Equal(HoldApproval.Approved, (await Anonymous(h).GetAsync(product.Id))!.Approval);
    }

    [Fact]
    public async Task TheImageRoute_ServesAWaitingPicture_OnlyToItsCreatorAndAppAdmins_AndKeepsTheEtag()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var (creator, product) = await WaitingProductAsync(h);

        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.NotFound>(await ServeAsync(Anonymous(h), product.Id));
        h.ActingUser = await h.AddMemberAsync("member", WallRole.Member);
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.NotFound>(await ServeAsync(Service(h), product.Id));

        h.ActingUser = creator;
        var http = Context();
        await (await ImageRoute(Service(h), product.Id, http)).ExecuteAsync(http);
        Assert.Equal(StatusCodes.Status200OK, http.Response.StatusCode);
        Assert.Equal($"\"{(await Service(h).GetAsync(product.Id))!.ImageSha}\"", http.Response.Headers.ETag.ToString());

        await AsAdminAsync(h, a => DecideAsync(a, product.Id, approve: true));
        Assert.IsNotType<Microsoft.AspNetCore.Http.HttpResults.NotFound>(await ServeAsync(Anonymous(h), product.Id));
    }

    [Fact]
    public async Task ARejectedProduct_IsHiddenFromOthers_AndItsCreatorCanFixAndSendItAgain()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var (creator, product) = await WaitingProductAsync(h);

        await AsAdminAsync(h, a => DecideAsync(a, product.Id, approve: false));

        h.ActingUser = creator;
        Assert.Equal(HoldApproval.Rejected, (await Service(h).GetAsync(product.Id))!.Approval);
        Assert.Equal(HoldApproval.Waiting, (await Service(h).UpdateAsync(product.Id, "Jug", "https://example.com/fixed")).Approval);
        await AsAdminAsync(h, async a => Assert.Contains(await a.ApprovalQueueAsync(), r => r.Product.Id == product.Id));
    }

    [Fact]
    public async Task ACreatorsChangeToAnApprovedProduct_IsAProposal_TheApprovedVersionStaysLive()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var (creator, product) = await WaitingProductAsync(h);
        await AsAdminAsync(h, a => DecideAsync(a, product.Id, approve: true));

        h.ActingUser = creator;
        var proposed = await Service(h).UpdateAsync(product.Id, "Jug XL", "https://example.com/xl");
        Assert.Equal(("Jug", "https://example.com/jug"), (proposed.Name, proposed.BuyUrl));
        Assert.Equal((HoldApproval.Waiting, "Jug XL"), (proposed.Proposal!.Approval, proposed.Proposal.Name));
        Assert.Null((await Anonymous(h).GetAsync(product.Id))!.Proposal);
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.NotFound>(await ServeAsync(Anonymous(h), product.Id, proposed: true));

        await AsAdminAsync(h, a => DecideAsync(a, product.Id, approve: false));
        Assert.Equal("https://example.com/jug", (await Anonymous(h).GetAsync(product.Id))!.BuyUrl);
        Assert.Equal(HoldApproval.Rejected, (await Service(h).GetAsync(product.Id))!.Proposal!.Approval);

        await Service(h).UpdateAsync(product.Id, "Jug XL", "https://example.com/xl");
        await AsAdminAsync(h, a => DecideAsync(a, product.Id, approve: true));
        var live = (await Anonymous(h).GetAsync(product.Id))!;
        Assert.Equal(("Jug XL", "https://example.com/xl"), (live.Name, live.BuyUrl));
    }

    [Fact]
    public async Task AnAppAdminsProductsAndEdits_AreApprovedAtOnce()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);

        var product = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        var edited = await Service(h).UpdateAsync(product.Id, "Jug 2", "https://example.com/2");

        Assert.Equal((HoldApproval.Approved, HoldApproval.Approved), (product.Approval, edited.Approval));
        Assert.Equal(("Jug 2", (HoldProductProposalView?)null), (edited.Name, edited.Proposal));
    }

    [Fact]
    public async Task ADecision_IsRefused_WhenTheCreatorChangedTheProductAfterTheAdminLookedAtIt()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var (creator, product) = await WaitingProductAsync(h);
        HoldProductReview? seen = null;
        await AsAdminAsync(h, async a => seen = (await a.ApprovalQueueAsync()).Single(r => r.Product.Id == product.Id));

        h.ActingUser = creator;
        await Service(h).UpdateAsync(product.Id, "Jug", "https://phish.example/jug");

        await AsAdminAsync(h, async a =>
        {
            var refused = await Assert.ThrowsAsync<UserFacingException>(() => a.ApproveAsync(product.Id, seen!.Version));
            Assert.Contains("changed since you opened it", refused.Message);
            await Assert.ThrowsAsync<UserFacingException>(() => a.RejectAsync(product.Id, seen.Version));
        });
        Assert.Equal(HoldApproval.Waiting, (await Service(h).GetAsync(product.Id))!.Approval);
    }

    [Fact]
    public async Task AnAppAdminsEdit_OfAWaitingProduct_LeavesItWaiting()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var (_, product) = await WaitingProductAsync(h);

        await AsAdminAsync(h, async _ =>
        {
            var renamed = await Service(h).UpdateAsync(product.Id, "Jug Big", "https://example.com/jug");
            Assert.Equal(HoldApproval.Waiting, renamed.Approval);
        });

        Assert.Null((await Anonymous(h).GetAsync(product.Id))!.BuyUrl);
    }

    [Fact]
    public async Task OnlyAnApprovedTarget_CanBeMergedInto()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var (_, waiting) = await WaitingProductAsync(h);
        HoldProductView approved = null!;
        await AsAdminAsync(h, async a =>
        {
            approved = await Service(h).EnsureAsync(h.WallId, "Kilter", "Jug");
            var refused = await Assert.ThrowsAsync<UserFacingException>(() => a.MergeProductsAsync(approved.Id, waiting.Id));
            Assert.Contains("Approve Jug first", refused.Message);
            await Assert.ThrowsAsync<UserFacingException>(() => a.MergeManufacturersAsync(approved.ManufacturerId, waiting.ManufacturerId));
        });
    }

    [Theory]
    [InlineData("https://phish.example")]
    [InlineData("Buy at www.example.com")]
    public async Task ANameWithAWebAddress_IsRefused(string name)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);

        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).EnsureAsync(h.WallId, name, "Jug"));
        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).EnsureAsync(h.WallId, "Euro Holds", name));
    }

    [Fact]
    public async Task AManufacturersCount_IsOfTheProductsTheReaderSees_AndStaleBytesAreNotServed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        await AsAdminAsync(h, async _ => await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Crimp"));
        var (_, waiting) = await WaitingProductAsync(h);

        h.ActingUser = await h.AddMemberAsync("member", WallRole.Member);
        Assert.Equal(1, (await Service(h).ListManufacturersAsync()).Single(m => m.Id == waiting.ManufacturerId).ProductCount);

        var stale = new HoldProductPicture(waiting.Id, 10, "image/jpeg", new byte[32], Proposed: false);
        Assert.Null(await Service(h).PictureBytesAsync(stale));
    }

    [Fact]
    public async Task AnApprovalThatLandsBetweenTheCreatorsReadAndSave_TurnsTheEditIntoAProposal()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var (creator, product) = await WaitingProductAsync(h);
        var racing = new RaceBeforeTransactionFactory(h.DbContextFactory.ConnectionString, db =>
            db.HoldProducts.Single(p => p.Id == product.Id).Approval = HoldApproval.Approved);
        var service = new HoldProductService(racing, h.CurrentUser, Substitute.For<IKioskContext>(), NullLogger<HoldProductService>.Instance);
        h.ActingUser = creator;

        var saved = await service.UpdateAsync(product.Id, "Jug", "https://phish.example/jug");

        Assert.Equal(HoldApproval.Approved, saved.Approval);
        Assert.Equal("https://example.com/jug", saved.BuyUrl);
        Assert.Equal((HoldApproval.Waiting, "https://phish.example/jug"), (saved.Proposal!.Approval, saved.Proposal.BuyUrl));
        Assert.Equal("https://example.com/jug", (await Anonymous(h).GetAsync(product.Id))!.BuyUrl);
    }

    private static async Task DecideAsync(HoldProductAdminService admin, Guid productId, bool approve)
    {
        var version = (await admin.ApprovalQueueAsync()).Single(r => r.Product.Id == productId).Version;
        await (approve ? admin.ApproveAsync(productId, version) : admin.RejectAsync(productId, version));
    }

    private static async Task<(User Creator, HoldProductView Product)> WaitingProductAsync(WallTestHarness h)
    {
        var creator = await h.AddMemberAsync("creator", WallRole.Moderator);
        h.ActingUser = creator;
        var product = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        await Service(h).UpdateAsync(product.Id, "Jug", "https://example.com/jug");
        product = await Service(h).SetImageAsync(product.Id, HoldProductServiceTests.Picture(64));
        Assert.Equal(HoldApproval.Waiting, product.Approval);
        return (creator, product);
    }

    private static async Task AsAdminAsync(WallTestHarness h, Func<HoldProductAdminService, Task> act)
    {
        var acting = h.ActingUser;
        h.ActingUser = h.Owner;
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.Owner);
        await act(new HoldProductAdminService(h.DbContextFactory, h.CurrentUser, Substitute.For<IKioskContext>(), NullLogger<HoldProductAdminService>.Instance));
        h.ActingUser = acting;
    }

    private static HoldProductService Service(WallTestHarness h, bool kiosk = false) => HoldProductServiceTests.Service(h, kiosk);

    private static HoldProductService Anonymous(WallTestHarness h)
    {
        var nobody = Substitute.For<ICurrentUserService>();
        nobody.GetCurrentUserAsync().Returns<Task<User>>(_ => throw new UnauthorizedAccessException());
        return new HoldProductService(h.DbContextFactory, nobody, Substitute.For<IKioskContext>(), NullLogger<HoldProductService>.Instance);
    }

    private static async Task<Blocwerk.Contracts.Documents.HoldsDocument> DocumentAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return (await HoldsDocumentBuilder.BuildAsync(db, h.WallId, default))!;
    }

    private static Task<IResult> ServeAsync(IHoldProductService products, Guid id, bool proposed = false) =>
        HoldProductImageEndpoints.ServeAsync(id, proposed, Context(), products);

    private static Task<IResult> ImageRoute(IHoldProductService products, Guid id, HttpContext http) =>
        HoldProductImageEndpoints.ServeAsync(id, proposed: false, http, products);

    private static DefaultHttpContext Context()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        http.Request.Method = HttpMethods.Get;
        http.Response.Body = new MemoryStream();
        return http;
    }
}
