// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A wall's own hold types: who may change them, the names allowed, and what a boulder keeps.</summary>
public sealed class WallHoldTypeServiceTests
{
    private static WallHoldTypeService Service(
        WallTestHarness h, bool kiosk = false, IDbContextFactory<BlocwerkDbContext>? factory = null)
    {
        var context = Substitute.For<IKioskContext>();
        context.IsKiosk.Returns(kiosk);
        return new WallHoldTypeService(factory ?? h.DbContextFactory, h.CurrentUser, context, NullLogger<WallHoldTypeService>.Instance);
    }

    private static IDbContextFactory<BlocwerkDbContext> Racing(WallTestHarness h, int bit, string name) =>
        new RacingDbContextFactory(h.DbContextFactory, db => db.WallHoldTypes.Add(
            new WallHoldType { WallId = h.WallId, Flag = (BoulderHoldType)(1 << bit), Name = name }));

    [Fact]
    public async Task TwoAdminsAddingAtOnce_GetTwoBits_AndTheSameNameIsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);

        var mine = await Service(h, factory: Racing(h, 16, "Theirs")).AddAsync(h.WallId, "Mine");
        Assert.Equal((BoulderHoldType)(1 << 17), mine.Flag);

        await Assert.ThrowsAsync<UserFacingException>(
            () => Service(h, factory: Racing(h, 18, "MONO")).AddAsync(h.WallId, "Mono"));
        await Assert.ThrowsAsync<UserFacingException>(
            () => Service(h, factory: Racing(h, 19, "Undercling")).RenameAsync(h.WallId, mine.Flag, "undercling"));
    }

    [Fact]
    public async Task AddRenameAndHide_AndTheBoulderKeepsTheType()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var types = Service(h);
        var mono = await types.AddAsync(h.WallId, "  Mono ");
        var gaston = await types.AddAsync(h.WallId, "Gaston");
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)]);
        await h.BoulderService.SetBoulderHoldTypesAsync(boulder.Id, mono.Flag | BoulderHoldType.Crimp);

        await types.RenameAsync(h.WallId, mono.Flag, "Monos");
        await types.SetHiddenAsync(h.WallId, mono.Flag, hidden: true);

        var catalog = await types.GetCatalogAsync(h.WallId);
        Assert.Equal((BoulderHoldType)(1 << 16), mono.Flag);
        Assert.Equal((BoulderHoldType)(1 << 17), gaston.Flag);
        Assert.Equal(["Crimp", "Monos"], catalog.ToNames(mono.Flag | BoulderHoldType.Crimp));
        Assert.DoesNotContain(catalog.Offered(), d => d.Value == mono.Flag);
        Assert.Contains(catalog.Offered(mono.Flag), d => d.Value == mono.Flag);
        await using var db = h.CreateContext();
        Assert.Equal(mono.Flag | BoulderHoldType.Crimp, (await db.Boulders.SingleAsync(b => b.Id == boulder.Id)).HoldTypes);
    }

    [Fact]
    public async Task AHiddenType_CannotBeNewlyAdded_ButABoulderThatHasItKeepsIt()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var mono = await Service(h).AddAsync(h.WallId, "Mono");
        var tagged = await h.BoulderService.CreateBoulderAsync(h.WallId, "Tagged", null, [new BoulderHoldInput(holds[0].Id)]);
        var plain = await h.BoulderService.CreateBoulderAsync(h.WallId, "Plain", null, [new BoulderHoldInput(holds[0].Id)]);
        await h.BoulderService.SetBoulderHoldTypesAsync(tagged.Id, mono.Flag);
        await Service(h).SetHiddenAsync(h.WallId, mono.Flag, hidden: true);

        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.SetBoulderHoldTypesAsync(plain.Id, mono.Flag));
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ReviseBoulderAsync(
            plain.Id, null, null, null, null, null, null, false, holdType: new BoulderHoldTypeChange(mono.Flag, mono.Flag)));
        await h.BoulderService.SetBoulderHoldTypesAsync(tagged.Id, mono.Flag | BoulderHoldType.Pinch);
        await h.BoulderService.ReviseBoulderAsync(
            tagged.Id, null, null, null, null, null, null, false, holdType: new BoulderHoldTypeChange(BoulderHoldType.Jug));

        await using var db = h.CreateContext();
        Assert.Equal(mono.Flag | BoulderHoldType.Jug, (await db.Boulders.SingleAsync(b => b.Id == tagged.Id)).HoldTypes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("crimp")]
    [InlineData("HeelHook")]
    [InlineData("heel-hook")]
    [InlineData("custom-16")]
    [InlineData("All")]
    [InlineData("MONO")]
    [InlineData("a name that is far too long for a chip")]
    public async Task ABadOrTakenName_IsRefused(string name)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        await Service(h).AddAsync(h.WallId, "Mono");

        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).AddAsync(h.WallId, name));
    }

    [Fact]
    public async Task TheWallHoldsFifteen()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        for (var i = 0; i < BoulderHoldTypes.MaxCustom; i++)
        {
            await Service(h).AddAsync(h.WallId, $"T{i}");
        }

        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).AddAsync(h.WallId, "One more"));
    }

    [Fact]
    public async Task OnlyAnAdmin_AndNeverAKiosk_ChangesHoldTypes()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(h, kiosk: true).AddAsync(h.WallId, "Mono"));
        h.ActingUser = member;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h).AddAsync(h.WallId, "Mono"));

        await using var db = h.CreateContext();
        Assert.Empty(await db.WallHoldTypes.ToListAsync());
    }

    [Fact]
    public async Task ATypeTheWallDoesNotHave_CannotBeStored()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)]);

        await Assert.ThrowsAsync<UserFacingException>(
            () => h.BoulderService.SetBoulderHoldTypesAsync(boulder.Id, (BoulderHoldType)(1 << 16)));
        await Assert.ThrowsAsync<UserFacingException>(
            () => h.BoulderService.SetBoulderHoldTypesAsync(boulder.Id, (BoulderHoldType)128));
    }

    [Fact]
    public async Task TheBouldersDocument_NamesTheWallsHoldTypes()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var mono = await Service(h).AddAsync(h.WallId, "Mono");
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)]);
        await h.BoulderService.SetBoulderHoldTypesAsync(boulder.Id, mono.Flag | BoulderHoldType.Crimp);

        await using var db = h.CreateContext();
        var built = await BouldersDocumentBuilder.BuildAsync(db, h.WallId, DocumentAudience.Members, CancellationToken.None);

        var document = built!.Value.Document;
        var documented = document.Boulders.Single();
        Assert.Equal(["Crimp", "Mono"], documented.HoldTypes);
        Assert.Equal("Crimp", documented.HoldType);
        var listed = Assert.Single(document.WallHoldTypes!);
        Assert.Equal(("Mono", 1 << 16, false), (listed.Name, listed.Flag, listed.Hidden));
        Assert.Null(document.WallStyles);
    }

    [Fact]
    public void ACustomTypeLink_SurvivesARename_AndUnknownNamesAreIgnored()
    {
        var flag = (BoulderHoldType)(1 << 16);
        var catalog = new BoulderHoldTypeCatalog([new WallHoldTypeDefinition(flag, "Mono", false)]);

        Assert.Equal("custom-16", BoulderHoldTypes.Slug(flag));
        Assert.Equal(flag, BoulderHoldTypes.FromSlug("custom-16"));
        Assert.Null(BoulderHoldTypes.FromSlug("custom-31"));
        Assert.Equal(flag | BoulderHoldType.HeelHook, catalog.FromNames(["mono", "Heel hook", "Nope"]));
        Assert.Equal(flag, catalog.FromName("custom-16"));
        Assert.Equal(["Heel hook", "custom-16"], catalog.ToKeys(flag | BoulderHoldType.HeelHook));
        var renamed = new BoulderHoldTypeCatalog([new WallHoldTypeDefinition(flag, "Monos", false)]);
        Assert.Equal(flag | BoulderHoldType.HeelHook, renamed.FromNames(catalog.ToKeys(flag | BoulderHoldType.HeelHook)));
        Assert.Null(BoulderHoldTypeCatalog.BuiltIn.FromName("custom-16"));
        Assert.Equal(new EffectiveHoldType(flag, false), BoulderHoldTypes.Effective(flag, []));
    }
}
