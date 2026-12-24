// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// Only an app admin makes, refreshes or looks over a demo: a wall owner or a member gets a refusal from every call, and
/// the card shows nothing to them. An app admin needs no membership; a new demo is read by nobody until its first
/// look-over is saved; and two creates or two saves at once neither make two demos nor fail.
/// </summary>
public sealed class DemoAdminServiceTests
{
    [Fact]
    public async Task AnAppAdmin_MakesADemo_AndTheCardShowsItOnBothWalls()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);

        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);

        var onSource = await demos.CardAsync(h.WallId, CancellationToken.None);
        Assert.Equal((false, made.WallId, made.ShareToken), (onSource.IsDemo, onSource.DemoWallId, onSource.ShareToken));
        var onDemo = await demos.CardAsync(made.WallId, CancellationToken.None);
        Assert.Equal((true, h.WallId, "Test Wall"), (onDemo.IsDemo, onDemo.SourceWallId, onDemo.SourceName));
        Assert.True(await demos.IsAppAdminAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ASecondDemoOfTheSameWall_IsRefused()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        await demos.CreateAsync(h.WallId, CancellationToken.None);

        await Assert.ThrowsAsync<UserFacingException>(() => demos.CreateAsync(h.WallId, CancellationToken.None));
    }

    [Fact]
    public async Task NobodyButAnAppAdmin_MakesRefreshesOrLooksOver()
    {
        using var h = new WallTestHarness();
        var (s, demos) = await DemoAdminScenario.SeedAsync(h, ownerIsAppAdmin: false);
        var made = await DemoSourceScenario.CopyAsync(h);
        var edit = new Core.Demo.DemoLookOverEdit(DemoLookOverKind.BoulderName, "Crimp line", "Line", DemoPhotoChoice.Keep);

        foreach (var who in new[] { h.Owner, s.Anna })
        {
            h.ActingUser = who;
            Assert.False(await demos.IsAppAdminAsync(CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.CreateAsync(h.WallId, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.RefreshAsync(made.WallId, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.CardAsync(made.WallId, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.LookOverAsync(made.WallId, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.SaveLookOverAsync(made.WallId, [edit], CancellationToken.None));
        }

        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Walls.IgnoreQueryFilters().CountAsync(w => w.IsDemo));
        Assert.False(await db.DemoLookOverChoices.AnyAsync());
    }

    [Fact]
    public async Task ANewDemo_IsReadByNobody_UntilItsFirstLookOverIsSaved()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);

        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        await demos.RefreshAsync(made.WallId, CancellationToken.None);

        Assert.Null(made.ShareToken);
        Assert.Null(await TokenAsync(h, made.WallId));
        var saved = await demos.SaveLookOverAsync(made.WallId, [], CancellationToken.None);
        Assert.NotNull(saved.ShareToken);
        Assert.Equal(saved.ShareToken, await TokenAsync(h, made.WallId));
        Assert.Equal(saved.ShareToken, (await demos.CardAsync(h.WallId, CancellationToken.None)).ShareToken);
    }

    [Fact]
    public async Task AnAppAdminWhoIsAMemberOfNeitherWall_LooksOverTheDemo()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h, ownerIsAppAdmin: false);
        var made = await DemoSourceScenario.CopyAsync(h);
        await using (var db = h.CreateContext())
        {
            h.ActingUser = new User { Identifier = "admin__sub-admin", DisplayName = "Admin", Role = IdentityRole.Admin };
            db.Users.Add(h.ActingUser);
            await db.SaveChangesAsync();
        }

        var sheet = await demos.LookOverAsync(made.WallId, CancellationToken.None);

        Assert.Equal(h.WallId, sheet.SourceWallId);
        var photo = Assert.Single(sheet.Items, i => i.Kind == DemoLookOverKind.PanelPhoto);
        Assert.NotNull(await demos.PhotoAsync(made.WallId, photo.Original, CancellationToken.None));
        Assert.Equal(made.WallId, (await demos.CardAsync(h.WallId, CancellationToken.None)).DemoWallId);
    }

    [Fact]
    public async Task TwoCreatesAtOnce_MakeOneDemo()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);

        async Task<bool> MadeAsync()
        {
            try
            {
                await demos.CreateAsync(h.WallId, CancellationToken.None);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        Assert.Single(await Task.WhenAll(MadeAsync(), MadeAsync()), made => made);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Walls.IgnoreQueryFilters().CountAsync(w => w.IsDemo));
    }

    [Fact]
    public async Task ASecondDemoRowOfTheSameWall_IsRefusedByTheIndex()
    {
        using var h = new WallTestHarness();
        await DemoAdminScenario.SeedAsync(h);
        await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        db.Walls.Add(new Wall { Name = "Second", OwnerId = h.Owner.Id, IsDemo = true, DemoSourceWallId = h.WallId });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Theory]
    [InlineData("UNIQUE constraint failed: Walls.DemoSourceWallId", true)]
    [InlineData("23505: duplicate key value violates unique constraint \"IX_Walls_DemoSourceWallId\"", true)]
    [InlineData("UNIQUE constraint failed: Walls.ShareToken", false)]
    [InlineData("23505: duplicate key value violates unique constraint \"IX_Users_Identifier\"", false)]
    public void OnlyAClashOnTheOneDemoIndex_ReadsAsASecondDemo(string message, bool secondDemo) =>
        Assert.Equal(secondDemo, Core.Demo.DemoAdminService.IsSecondDemo(new DbUpdateException("Save failed.", new InvalidOperationException(message))));

    [Fact]
    public async Task TwoSavesAtOnce_BothLand_AsOneChoice()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);

        Task<Core.Demo.DemoCopyResult> Save(string name) => demos.SaveLookOverAsync(
            made.WallId, [new Core.Demo.DemoLookOverEdit(DemoLookOverKind.BoulderName, "Crimp line", name, DemoPhotoChoice.Keep)], CancellationToken.None);
        await Task.WhenAll(Save("One"), Save("Two"));

        await using var db = h.CreateContext();
        var choice = await db.DemoLookOverChoices.SingleAsync();
        Assert.Contains(choice.Replacement, new[] { "One", "Two" });
    }

    [Fact]
    public async Task ARefreshOfAWallThatIsNotADemo_IsRefused()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);

        await Assert.ThrowsAsync<UserFacingException>(() => demos.RefreshAsync(h.WallId, CancellationToken.None));
        await Assert.ThrowsAsync<UserFacingException>(() => demos.LookOverAsync(h.WallId, CancellationToken.None));
    }

    private static async Task<string?> TokenAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        return await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.ShareToken).SingleAsync();
    }
}
