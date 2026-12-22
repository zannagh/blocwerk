// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// The look-over lists every copied name and photo; a rename or a photo choice shows on the demo at once and on every
/// later refresh, and a save that names something not on the list, or a name that does not fit, is refused.
/// </summary>
public sealed class DemoLookOverTests
{
    [Fact]
    public async Task TheList_HasEveryCopiedNameAndPhoto()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);

        var sheet = await demos.LookOverAsync(made.WallId, CancellationToken.None);

        Assert.Equal((h.WallId, "Test Wall", made.ShareToken), (sheet.SourceWallId, sheet.SourceName, sheet.ShareToken));
        Assert.Contains(sheet.Items, i => i is { Kind: DemoLookOverKind.WallName, Original: "Test Wall" });
        Assert.Equal(
            ["Crimp line", "Crimp line, sit"],
            sheet.Items.Where(i => i.Kind == DemoLookOverKind.BoulderName).Select(i => i.Original));
        var panel = Assert.Single(sheet.Items, i => i.Kind == DemoLookOverKind.PanelPhoto);
        await using var db = h.CreateContext();
        Assert.Equal((await db.WallPanels.SingleAsync(p => p.WallId == made.WallId)).Id, panel.DemoPanelId);
        Assert.Equal("Panel 1, 1", panel.Place);
    }

    [Fact]
    public async Task ARename_ShowsAtOnce_AndStaysOverARefresh()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);

        await demos.SaveLookOverAsync(
            made.WallId,
            [
                new DemoLookOverEdit(DemoLookOverKind.BoulderName, "Crimp line", "  The line  ", DemoPhotoChoice.Keep),
                new DemoLookOverEdit(DemoLookOverKind.WallName, "Test Wall", "The Attic", DemoPhotoChoice.Keep),
            ],
            CancellationToken.None);
        await demos.RefreshAsync(made.WallId, CancellationToken.None);

        await using var db = h.CreateContext();
        var names = await db.Boulders.Where(b => b.WallId == made.WallId).Select(b => b.Name).ToListAsync();
        Assert.Equal(["Crimp line, sit", "The line"], names.Order());
        Assert.Equal("The Attic · Demo", (await db.Walls.SingleAsync(w => w.Id == made.WallId)).Name);
        var sheet = await demos.LookOverAsync(made.WallId, CancellationToken.None);
        Assert.Equal("The line", sheet.Items.Single(i => i.Original == "Crimp line").Replacement);
    }

    [Fact]
    public async Task ClearingARename_ShowsTheNameAgain()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        await demos.SaveLookOverAsync(made.WallId, [Rename("Crimp line", "X")], CancellationToken.None);

        await demos.SaveLookOverAsync(made.WallId, [Rename("Crimp line", " ")], CancellationToken.None);

        await using var db = h.CreateContext();
        Assert.True(await db.Boulders.AnyAsync(b => b.WallId == made.WallId && b.Name == "Crimp line"));
        Assert.False(await db.DemoLookOverChoices.AnyAsync());
    }

    [Fact]
    public async Task APanelPhotoLeftOut_IsNotCopied_NorItsZoom()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        var sha = await SourcePanelShaAsync(h);

        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(DemoLookOverKind.PanelPhoto, sha, null, DemoPhotoChoice.LeaveOut)], CancellationToken.None);

        await using var db = h.CreateContext();
        var panel = await db.WallPanels.SingleAsync(p => p.WallId == made.WallId);
        Assert.Equal((null, null), (panel.Photo, panel.PhotoSha256));
        Assert.False(await db.WallScanZooms.AnyAsync(z => z.Panel.WallId == made.WallId));
    }

    [Fact]
    public async Task APanelPhotoReplaced_ShowsThePanelsEarlierPhoto_OrNoneWithoutOne()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        var sha = await SourcePanelShaAsync(h);
        var earlier = CaptureScenario.TinyJpeg(7);
        await using (var seed = h.CreateContext())
        {
            seed.WallPanels.Add(new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Photo = earlier, PhotoContentType = "image/jpeg", Generation = 0 });
            await seed.SaveChangesAsync();
        }

        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(DemoLookOverKind.PanelPhoto, sha, null, DemoPhotoChoice.EarlierPhoto)], CancellationToken.None);

        await using var db = h.CreateContext();
        var panel = await db.WallPanels.SingleAsync(p => p.WallId == made.WallId);
        Assert.NotNull(panel.Photo);
        Assert.NotEqual(Convert.FromHexString(sha), panel.PhotoSha256);
    }

    [Fact]
    public async Task ASave_IsRefused_ForWhatIsNotOnTheList_OrDoesNotFit()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);

        Task Save(DemoLookOverEdit edit) => demos.SaveLookOverAsync(made.WallId, [edit], CancellationToken.None);
        await Assert.ThrowsAsync<UserFacingException>(() => Save(Rename("Draft", "X")));
        await Assert.ThrowsAsync<UserFacingException>(() => Save(Rename("Crimp line", new string('x', 257))));
        await Assert.ThrowsAsync<UserFacingException>(() => Save(new DemoLookOverEdit(DemoLookOverKind.BoulderName, "Crimp line", null, DemoPhotoChoice.LeaveOut)));
        await Assert.ThrowsAsync<UserFacingException>(() => Save(new DemoLookOverEdit(DemoLookOverKind.PanelPhoto, "00", null, DemoPhotoChoice.LeaveOut)));

        await using var db = h.CreateContext();
        Assert.False(await db.DemoLookOverChoices.AnyAsync());
    }

    [Fact]
    public void TwoStylesRenamedAlike_AreRefused()
    {
        DemoLookOverItem Style(string name) => new(DemoLookOverKind.StyleName, name, null, DemoPhotoChoice.Keep, null, null);

        var error = Assert.Throws<UserFacingException>(() => DemoLookOverRules.Check(
            [Style("Anna's crimps"), Style("Pinches")],
            [new DemoLookOverEdit(DemoLookOverKind.StyleName, "Anna's crimps", "pinches", DemoPhotoChoice.Keep)]));
        Assert.Contains("styles", error.Message);
    }

    private static DemoLookOverEdit Rename(string original, string to) =>
        new(DemoLookOverKind.BoulderName, original, to, DemoPhotoChoice.Keep);

    private static async Task<string> SourcePanelShaAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return ContentHash.ToHex((await db.WallPanels.SingleAsync(p => p.WallId == h.WallId)).PhotoSha256)!;
    }
}
