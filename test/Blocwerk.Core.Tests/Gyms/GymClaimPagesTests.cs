// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Administration;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The app admins' list of claims on gyms: what the choice on a card does.</summary>
public sealed class GymClaimPagesTests
{
    private const string Why = "We run the hall since 2019.";

    [Fact]
    public async Task ByDefaultAnApproval_JoinsTheClaimant_NextToTheCurrentAdmins()
    {
        using var h = new WallTestHarness();
        var (page, gymId, sam, owner) = await OpenAsync(h);

        Assert.Contains("Approve: add as admin", page.Kit.Html, StringComparison.Ordinal);
        Assert.Equal(GymClaimApproval.AddAdmin, page.Entry.How);
        await page.Page.ApproveAsync(page.Entry);

        Assert.Empty(page.Page.Waiting!);
        Assert.Null(page.Page.Error);
        await using var db = h.CreateContext();
        Assert.Equal(owner.Id, (await db.Gyms.SingleAsync(g => g.Id == gymId)).OwnerId);
        Assert.Equal(GymRole.Admin, (await db.GymMembers.SingleAsync(m => m.GymId == gymId && m.UserId == sam.Id)).Role);
        Assert.Equal(GymRole.Admin, (await db.GymMembers.SingleAsync(m => m.GymId == gymId && m.UserId == owner.Id)).Role);
    }

    [Fact]
    public async Task TheTakeOverChoice_HandsTheGymOver_AndTheCurrentAdminsBecomeModerators()
    {
        using var h = new WallTestHarness();
        var (page, gymId, sam, owner) = await OpenAsync(h);

        page.Entry.How = GymClaimApproval.HandOver;
        await page.Page.ApproveAsync(page.Entry);

        Assert.Empty(page.Page.Waiting!);
        await using var db = h.CreateContext();
        Assert.Equal(sam.Id, (await db.Gyms.SingleAsync(g => g.Id == gymId)).OwnerId);
        Assert.Equal(GymRole.Admin, (await db.GymMembers.SingleAsync(m => m.GymId == gymId && m.UserId == sam.Id)).Role);
        Assert.Equal(GymRole.Moderator, (await db.GymMembers.SingleAsync(m => m.GymId == gymId && m.UserId == owner.Id)).Role);
    }

    [Fact]
    public async Task TheCard_OffersTwoChoices_AndNoThirdOne()
    {
        using var h = new WallTestHarness();
        var (page, _, _, _) = await OpenAsync(h);

        Assert.Contains("Join: sam becomes an admin next to the current ones", page.Kit.Html, StringComparison.Ordinal);
        Assert.Contains("Take over: sam maintains the gym, the current admins become moderators", page.Kit.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("take the role from everybody", page.Kit.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, Enum.GetValues<GymClaimApproval>().Length);
    }

    [Fact]
    public async Task TheClaimCard_IsOfferedToAModerator_NotToAnAdmin_AndNotOnAKiosk()
    {
        using var h = new WallTestHarness();
        var (mod, admin) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "gymadmin"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (mod, GymRole.Moderator), (admin, GymRole.Admin));
        var at = new Dictionary<string, object?> { ["GymId"] = gymId };
        var kiosk = Substitute.For<Blocwerk.Core.Abstractions.IKioskContext>();
        kiosk.IsKiosk.Returns(true);

        Assert.Contains("Do you run this gym?", (await GymPageKit.RenderAsync<Blocwerk.Web.Components.Pages.Gyms.GymPage>(h, mod, $"gyms/{gymId}", at)).Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Do you run this gym?", (await GymPageKit.RenderAsync<Blocwerk.Web.Components.Pages.Gyms.GymPage>(h, admin, $"gyms/{gymId}", at)).Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Do you run this gym?", (await GymPageKit.RenderAsync<Blocwerk.Web.Components.Pages.Gyms.GymPage>(h, mod, $"gyms/{gymId}", at, kiosk: kiosk)).Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AModerator_MayClaim_AndBecomesAnAdmin()
    {
        using var h = new WallTestHarness();
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        var mod = await GymKit.AccountAsync(h, "mod");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (mod, GymRole.Moderator));
        var current = Substitute.For<Blocwerk.Core.Abstractions.ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(mod);
        var claim = await new GymClaimService(
            h.DbContextFactory, current, GymKit.HandOversAs(h, mod), Microsoft.Extensions.Logging.Abstractions.NullLogger<GymClaimService>.Instance, null, null)
            .ClaimAsync(new GymClaimDraft(gymId, GymRelation.Staff, Why));
        current = Substitute.For<Blocwerk.Core.Abstractions.ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(admin);

        await new GymClaimService(
            h.DbContextFactory, current, GymKit.HandOversAs(h, admin), Microsoft.Extensions.Logging.Abstractions.NullLogger<GymClaimService>.Instance, null, null)
            .ApproveAsync(claim.Id);

        await using var db = h.CreateContext();
        Assert.Equal(GymRole.Admin, (await db.GymMembers.SingleAsync(m => m.GymId == gymId && m.UserId == mod.Id)).Role);
    }

    private static async Task<Opened> OpenAsync(WallTestHarness h)
    {
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        var current = Substitute.For<Blocwerk.Core.Abstractions.ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(sam);
        var asSam = new GymClaimService(
            h.DbContextFactory, current, GymKit.HandOversAs(h, sam), Microsoft.Extensions.Logging.Abstractions.NullLogger<GymClaimService>.Instance, null, null);
        await asSam.ClaimAsync(new GymClaimDraft(gymId, GymRelation.Operator, Why));

        var kit = await GymPageKit.RenderAsync<GymClaims>(h, admin, "administration/gym-requests");
        var page = kit.The<GymClaims>();
        return new Opened(kit, page, Assert.Single(page.Waiting!), gymId, sam, owner);
    }

    private sealed record Opened(GymPageKit Kit, GymClaims Page, GymClaimEntry Entry, Guid GymId, User Sam, User Owner)
    {
        public void Deconstruct(out Opened page, out Guid gymId, out User sam, out User owner) => (page, gymId, sam, owner) = (this, GymId, Sam, Owner);
    }
}
