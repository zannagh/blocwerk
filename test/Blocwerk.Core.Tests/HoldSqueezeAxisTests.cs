// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A pinch's squeeze axis (<see cref="Hold.SqueezeDx"/>, <see cref="Hold.SqueezeDy"/>): unsigned, so stored with one sign;
/// written by the editor's edit and kept when left out; refused without a direction; cleared by a "changed" mark; in the
/// revision, the documents, the app's read, new holds, merges, splits, twins of another aspect, link reconciliation and
/// the undo print. Mirrors HoldPullDirectionTests and HoldPullCarryTests.
/// </summary>
public sealed class HoldSqueezeAxisTests
{
    private static readonly (int Width, int Height) Landscape = (4000, 3000);
    private static readonly (int Width, int Height) Portrait = (3000, 4000);

    [Fact]
    public async Task AnEdit_StoresTheAxisWithOneSign_CountsTheRevision_KeepsItWhenLeftOut_AndClearsItOnNull()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var revision = (await ReadAsync(h, hold.Id)).Revision;

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Squeeze = Axis(-0.03, 0.01) });
        var set = await ReadAsync(h, hold.Id);
        Assert.Equal((0.03, -0.01, revision + 1), (set.SqueezeDx, set.SqueezeDy, set.Revision));

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Color = "blue" });
        Assert.Equal(0.03, (await ReadAsync(h, hold.Id)).SqueezeDx);

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Squeeze = FieldUpdate<ShapePoint?>.Set(null) });
        Assert.Null((await ReadAsync(h, hold.Id)).GetSqueeze());
    }

    [Theory]
    [InlineData(0.0, 0.03, 0.0, 0.03)]
    [InlineData(0.0, -0.03, 0.0, 0.03)]
    [InlineData(-0.01, -0.02, 0.01, 0.02)]
    public void AnAxis_AndItsOpposite_AreStoredTheSame(double dx, double dy, double storedDx, double storedDy)
    {
        var hold = new Hold();

        hold.SetSqueeze(new ShapePoint { Dx = dx, Dy = dy });

        Assert.Equal((storedDx, storedDy), (hold.SqueezeDx, hold.SqueezeDy));
    }

    [Fact]
    public async Task AnAxisWithoutADirection_IsRefused_AndTheStoredAxisStays()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Squeeze = Axis(0.02, 0) });

        await Assert.ThrowsAsync<UserFacingException>(() => h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Squeeze = Axis(0, 0) }));
        Assert.Throws<ArgumentException>(() => new Hold().SetSqueeze(new ShapePoint { Dx = double.NaN, Dy = 0 }));

        Assert.Equal(0.02, (await ReadAsync(h, hold.Id)).SqueezeDx);
    }

    [Fact]
    public async Task MarkingTheHoldChanged_ClearsTheAxis_AndACloneCarriesIt()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Squeeze = Axis(0.02, 0.01) });

        await h.WallService.MarkHoldModifiedAsync(hold.Id);

        Assert.Null((await ReadAsync(h, hold.Id)).GetSqueeze());
        Assert.Equal((0.02, 0.01), (new Hold { SqueezeDx = 0.02, SqueezeDy = 0.01 }.Clone().SqueezeDx, 0.01));
    }

    [Fact]
    public async Task TheHoldsDocument_AndTheAppsRead_CarryTheAxis_AndTheAppsBatchKeepsIt()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 2);
        await h.WallService.UpdateHoldAsync(holds[0].Id, Edit(holds[0]) with { Squeeze = Axis(0, 0.04) });

        await using var db = h.CreateContext();
        var document = (await HoldsDocumentBuilder.BuildAsync(db, h.WallId, default))!;
        Assert.Equal(new DocumentPoint(0, 0.04), document.Holds.Single(d => d.Id == holds[0].Id).Squeeze);
        Assert.DoesNotContain("\"squeeze\"", JsonSerializer.Serialize(document.Holds.Single(d => d.Id == holds[1].Id), DataDocumentSchema.Options));

        Assert.Equal(0.04, DevicePanelHold.From(await ReadAsync(h, holds[0].Id)).Squeeze!.Dy);
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var json in new[]
        {
            """{ "id": "00000000-0000-0000-0000-000000000001", "x": 0.5, "y": 0.5, "radius": 0.02, "category": "Hand" }""",
            """{ "id": "00000000-0000-0000-0000-000000000001", "keepAbsent": true, "color": null }""",
        })
        {
            Assert.False(JsonSerializer.Deserialize<DevicePanelHoldUpdate>(json, web)!.ToEdit(new Dictionary<Guid, Guid>()).Squeeze.HasValue);
        }
    }

    [Fact]
    public async Task ANewHold_IsSavedWithItsAxis()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var added = await h.WallService.AddHoldAsync(h.WallId, 0.4, 0.4, 0.02, null, squeeze: new ShapePoint { Dx = -0.02, Dy = 0 });
        var panel = await EnrichmentScenario.AddPanelAsync(h, livePhoto: [1, 2, 3]);
        var panels = new WallPanelService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);
        var onPanel = await panels.AddPanelHoldAsync(h.WallId, panel, 0.5, 0.5, 0.02, squeeze: new ShapePoint { Dx = 0, Dy = 0.02 });

        Assert.Equal((0.02, 0.0), ((await ReadAsync(h, added.Id)).SqueezeDx, (await ReadAsync(h, added.Id)).SqueezeDy));
        Assert.Equal(0.02, (await ReadAsync(h, onPanel)).SqueezeDy);
    }

    [Fact]
    public async Task AMergeFillsTheAxis_BothComponentsTogether_AndASplitGivesTheNewPartIt()
    {
        var kept = new Hold();
        HoldMergeRules.MergeFlags(kept, new Hold { SqueezeDx = 0.01, SqueezeDy = 0.02 });
        HoldMergeRules.MergeFlags(kept, new Hold { SqueezeDx = 0.05, SqueezeDy = 0 });
        Assert.Equal((0.01, 0.02), (kept.SqueezeDx, kept.SqueezeDy));

        using var h = new WallTestHarness();
        var s = await HoldDuplicateScenario.CreateAsync(h);
        var hold = await s.AddHoldAsync(0.30, 0.30, 0.04, auto: true, shape: HoldToolSeed.Octagon(0.04));
        await using (var db = h.CreateContext())
        {
            await db.Holds.Where(x => x.Id == hold).ExecuteUpdateAsync(u => u.SetProperty(x => x.SqueezeDx, 0.05).SetProperty(x => x.SqueezeDy, 0.0));
        }

        var result = await s.MergeSplit().SplitAsync(h.WallId, hold, [new(0.31, 0.20), new(0.31, 0.40)], []);

        Assert.Equal(0.05, (await s.HoldsAsync())[result.OtherHoldId].SqueezeDx);
    }

    [Fact]
    public void ATwinOnAPhotoOfAnotherAspect_GetsTheAxisTurnedForItsPhoto_WithOneSign()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var sizes = new Dictionary<Guid, (int, int)> { [a] = Landscape, [b] = Portrait };
        var edited = new Hold { WallPanelId = a };
        edited.SetSqueeze(new ShapePoint { Dx = -0.01, Dy = 0.01 * 4 / 3 });
        var twin = new Hold { WallPanelId = b };

        Assert.True(HoldPropertySync.CopyChangedAppearance(new Hold { WallPanelId = a }, edited, twin, sizes));

        var angle = Math.Atan2(twin.SqueezeDy!.Value * Portrait.Height, twin.SqueezeDx!.Value * Portrait.Width) * 180 / Math.PI;
        Assert.Equal(-45, angle, 6);
        Assert.True(twin.SqueezeDx >= 0);
    }

    [Fact]
    public void LinkReconciliation_FillsAMissingAxis_AndKeepsOneThatIsSet()
    {
        var first = new Hold { SqueezeDx = 0.02, SqueezeDy = 0 };
        var empty = new Hold();
        var own = new Hold { SqueezeDx = 0, SqueezeDy = 0.02 };

        LinkedHoldSyncRules.Apply([first, empty, own], new HoldSyncReport());

        Assert.Equal((0.02, 0.0), (empty.SqueezeDx, empty.SqueezeDy));
        Assert.Equal((0.0, 0.02), (own.SqueezeDx, own.SqueezeDy));
    }

    [Fact]
    public void TheUndoPrint_SeesASqueezeOnlyEdit_TellsItFromAPull_AndIsUnchangedWithout()
    {
        var plain = new Hold { X = 0.3, Y = 0.4, Radius = 0.02 };
        var squeezed = new Hold { X = 0.3, Y = 0.4, Radius = 0.02, SqueezeDx = 0.02, SqueezeDy = 0 };
        var pulled = new Hold { X = 0.3, Y = 0.4, Radius = 0.02, PullDx = 0.02, PullDy = 0 };

        Assert.NotEqual(WallStateReader.Print(plain), WallStateReader.Print(squeezed));
        Assert.NotEqual(WallStateReader.Print(pulled), WallStateReader.Print(squeezed));
        Assert.Equal(WallStateReader.Print(plain), WallStateReader.Print(new Hold { X = 0.3, Y = 0.4, Radius = 0.02 }));
    }

    [Fact]
    public void AVerticalAxisDrawnUpward_IsStoredWithAPlainZero_SoItPrintsTheSame()
    {
        var up = new Hold();
        up.SetSqueeze(new ShapePoint { Dx = 0, Dy = -0.03 });
        var down = new Hold();
        down.SetSqueeze(new ShapePoint { Dx = 0, Dy = 0.03 });

        Assert.False(double.IsNegative(up.SqueezeDx!.Value));
        Assert.Equal(WallStateReader.Print(down), WallStateReader.Print(up));
    }

    [Fact]
    public void ADragStartedBesideAHold_PicksTheNearestOneInReach_AndNoneFarAway()
    {
        var near = new Hold { X = 0.30, Y = 0.30, Radius = 0.02 };
        var other = new Hold { X = 0.36, Y = 0.30, Radius = 0.02 };

        Assert.Same(near, Blocwerk.Web.Components.Shared.HoldTools.SqueezeStartPick.Nearest([near, other], 0.30, 0.33));
        Assert.Null(Blocwerk.Web.Components.Shared.HoldTools.SqueezeStartPick.Nearest([near, other], 0.30, 0.40));
    }

    private static FieldUpdate<ShapePoint?> Axis(double dx, double dy) => FieldUpdate<ShapePoint?>.Set(new ShapePoint { Dx = dx, Dy = dy });

    private static HoldEdit Edit(Hold hold) => new() { X = hold.X, Y = hold.Y, Radius = hold.Radius };

    private static async Task<Hold> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Holds.AsNoTracking().SingleAsync(x => x.Id == id);
    }
}
