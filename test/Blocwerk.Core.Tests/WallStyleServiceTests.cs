// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A wall's own styles: who may change them, the names allowed, and what a boulder keeps.</summary>
public sealed class WallStyleServiceTests
{
    private static WallStyleService Service(WallTestHarness h, bool kiosk = false)
    {
        var context = Substitute.For<IKioskContext>();
        context.IsKiosk.Returns(kiosk);
        return new WallStyleService(h.DbContextFactory, h.CurrentUser, context, NullLogger<WallStyleService>.Instance);
    }

    [Fact]
    public async Task AddRenameAndHide_AndTheBoulderKeepsTheStyle()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var styles = Service(h);
        var slab = await styles.AddAsync(h.WallId, "  Slab ");
        var morpho = await styles.AddAsync(h.WallId, "Morpho");
        var boulder = await h.BoulderService.CreateBoulderAsync(
            h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)], styles: slab.Flag | BoulderStyle.Power);

        await styles.RenameAsync(h.WallId, slab.Flag, "Slabby");
        await styles.SetHiddenAsync(h.WallId, slab.Flag, hidden: true);

        var catalog = await styles.GetCatalogAsync(h.WallId);
        Assert.Equal((BoulderStyle)(1 << 16), slab.Flag);
        Assert.Equal((BoulderStyle)(1 << 17), morpho.Flag);
        Assert.Equal(["Power", "Slabby"], catalog.ToNames(slab.Flag | BoulderStyle.Power));
        Assert.DoesNotContain(catalog.Offered(), d => d.Value == slab.Flag);
        Assert.Contains(catalog.Offered(slab.Flag), d => d.Value == slab.Flag);
        await using var db = h.CreateContext();
        Assert.Equal(slab.Flag | BoulderStyle.Power, (await db.Boulders.SingleAsync(b => b.Id == boulder.Id)).Styles);
    }

    [Theory]
    [InlineData("")]
    [InlineData("power")]
    [InlineData("All")]
    [InlineData("SLAB")]
    [InlineData("a name that is far too long for a chip")]
    public async Task ABadOrTakenName_IsRefused(string name)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        await Service(h).AddAsync(h.WallId, "Slab");

        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).AddAsync(h.WallId, name));
    }

    [Fact]
    public async Task TheWallHoldsFifteen()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        for (var i = 0; i < BoulderStyles.MaxCustom; i++)
        {
            await Service(h).AddAsync(h.WallId, $"S{i}");
        }

        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).AddAsync(h.WallId, "One more"));
    }

    [Fact]
    public async Task OnlyAnAdmin_AndNeverAKiosk_ChangesStyles()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);

        await Assert.ThrowsAnyAsync<Exception>(() => Service(h, kiosk: true).AddAsync(h.WallId, "Slab"));
        h.ActingUser = member;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h).AddAsync(h.WallId, "Slab"));

        await using var db = h.CreateContext();
        Assert.Empty(await db.WallStyles.ToListAsync());
    }

    [Fact]
    public async Task AStyleTheWallDoesNotHave_CannotBeStored()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)]);

        await Assert.ThrowsAsync<UserFacingException>(
            () => h.BoulderService.SetBoulderStyleAsync(boulder.Id, (BoulderStyle)(1 << 16), on: true));
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.CreateBoulderAsync(
            h.WallId, "C", null, [new BoulderHoldInput(holds[0].Id)], styles: (BoulderStyle)(1 << 20)));
    }

    [Fact]
    public async Task TheBouldersDocument_NamesTheWallsStyles()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var slab = await Service(h).AddAsync(h.WallId, "Slab");
        await h.BoulderService.CreateBoulderAsync(h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)], styles: slab.Flag);

        await using var db = h.CreateContext();
        var built = await BouldersDocumentBuilder.BuildAsync(db, h.WallId, DocumentAudience.Members, CancellationToken.None);

        var document = built!.Value.Document;
        Assert.Equal(["Slab"], document.Boulders.Single().Styles);
        Assert.Equal("Slab", Assert.Single(document.WallStyles!).Name);
    }

    [Fact]
    public void ACustomStyleLink_SurvivesARename_AndUnknownNamesAreIgnored()
    {
        var flag = (BoulderStyle)(1 << 16);
        var catalog = new BoulderStyleCatalog([new WallStyleDefinition(flag, "Slab", false)]);

        Assert.Equal("custom-16", BoulderStyles.Slug(flag));
        Assert.Equal(flag, BoulderStyles.FromSlug("custom-16"));
        Assert.Null(BoulderStyles.FromSlug("custom-31"));
        Assert.Equal(flag | BoulderStyle.Fingery, catalog.FromNames(["slab", "Fingery", "Nope"]));
    }
}
