// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>
/// What the readers say: a hold without a turn, hand or arrow choice reads exactly as before; one with them carries them;
/// a direction from a shape is put beside the stored one in the editor and in its place in a read-only document.
/// </summary>
public sealed class HoldGripReadTests
{
    private static readonly JsonSerializerOptions Api = new JsonOptions().JsonSerializerOptions;
    private static readonly Guid Frame = Guid.NewGuid();
    private static readonly ShapeDirection Shape = new(Frame, new Vector3(0, -1, 0), null, HoldForHand.Left);
    private static readonly PhotoSize Photo = new(4000, 3000);
    private static readonly string[] NewKeys = ["turn", "forHand", "useWallArrow", "counted"];

    [Fact]
    public async Task AHoldWithoutThem_ReadsAsBefore_EverywhereAsync()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        await using var db = h.CreateContext();
        var stored = (await db.Holds.FindAsync(hold.Id))!;
        (stored.PullDx, stored.PullDy, stored.SqueezeDx, stored.SqueezeDy) = (0.01, 0.02, 0.03, 0);
        await db.SaveChangesAsync();

        var document = (await HoldsDocumentBuilder.BuildAsync(db, h.WallId, default))!.Holds.Single();
        var then = DeviceGenerationHolds.Of(
            new Boulder { Name = "Then" }, 1, [new(stored, HoldType.Normal, default)]).Holds.Single();
        string[] json =
        [
            JsonSerializer.Serialize(document, DataDocumentSchema.Options),
            JsonSerializer.Serialize(then, Api),
            JsonSerializer.Serialize(DevicePanelHold.From(stored), Api),
        ];

        Assert.All(json, one => Assert.All(NewKeys, key => Assert.DoesNotContain($"\"{key}\":", one)));
        Assert.Equal((new DocumentPoint(0.01, 0.02), new DocumentPoint(0.03, 0)), (document.Pull, document.Squeeze));
        Assert.Equal((new DocumentPoint(0.01, 0.02), new DocumentPoint(0.03, 0)), (then.Pull, then.Squeeze));
        var guest = OnGuestPage(stored);
        Assert.Equal((0.01, 0.02, 0.03, 0.0), (guest.PullDx, guest.PullDy, guest.SqueezeDx, guest.SqueezeDy));
    }

    [Fact]
    public async Task AHoldWithThem_SaysThemInTheDocumentsAndTheEditorAsync()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        await using var db = h.CreateContext();
        var stored = (await db.Holds.FindAsync(hold.Id))!;
        (stored.TurnDeg, stored.ForHand, stored.UseWallArrow) = (90, HoldForHand.Both, true);
        await db.SaveChangesAsync();

        var document = (await HoldsDocumentBuilder.BuildAsync(db, h.WallId, default))!.Holds.Single();
        var editor = DevicePanelHold.From(stored);
        var then = DeviceGenerationHolds.Of(new Boulder { Name = "Then" }, 1, [new(stored, HoldType.Normal, default)]).Holds.Single();

        Assert.Equal((90.0, "Both", true), (document.Turn, document.ForHand, document.UseWallArrow));
        Assert.Equal((90.0, "Both", true), (then.Turn, then.ForHand, then.UseWallArrow));
        Assert.Equal((90.0, "Both", true, null), (editor.Turn, editor.ForHand, editor.UseWallArrow, editor.Counted));
    }

    [Fact]
    public void AShapesDirection_IsBesideTheStoredOneInTheEditor_AndInItsPlaceInADocument()
    {
        var hold = new Hold { Radius = 0.02, PullDx = -0.02, PullDy = 0, TurnDeg = 90, TurnFrameId = Frame };

        var editor = DevicePanelHold.From(hold, shape: Shape, photo: Photo);
        var document = HoldsDocumentGrip.With(Bare(hold), StoredDirections.Of(hold), Shape, Photo);

        Assert.Equal((-0.02, 0.0), (editor.Pull!.Dx, editor.Pull.Dy));
        Assert.Equal(0.04, editor.Counted!.Pull!.Dx, 9);
        Assert.Equal(("Scan", "Left", null), (editor.Counted.From, editor.Counted.ForHand, editor.ForHand));
        Assert.Equal(0.04, document.Pull!.Dx, 9);
        Assert.Equal("Left", document.ForHand);
        Assert.Equal((-0.02, 0.0), (hold.PullDx, hold.PullDy));
    }

    [Fact]
    public void AnUpdateFromAnOldApp_KeepsThem_AndASentValueOrNullIsWritten()
    {
        var none = Edit("""{ "id": "00000000-0000-0000-0000-000000000001", "x": 0.5, "y": 0.5, "radius": 0.02, "category": "Hand" }""");
        Assert.Equal((false, false, false), (none.Turn.HasValue, none.ForHand.HasValue, none.UseWallArrow.HasValue));

        var sent = Edit("""{ "id": "00000000-0000-0000-0000-000000000001", "keepAbsent": true, "turn": 45, "forHand": "Right", "useWallArrow": true }""");
        Assert.Equal((45.0, HoldForHand.Right, true), (sent.Turn.Value, sent.ForHand.Value, sent.UseWallArrow.Value));

        var nulls = Edit("""{ "id": "00000000-0000-0000-0000-000000000001", "keepAbsent": true, "turn": null, "forHand": null }""");
        Assert.Equal((true, null, HoldForHand.NotSaid, false), (nulls.Turn.HasValue, nulls.Turn.Value, nulls.ForHand.Value, nulls.UseWallArrow.HasValue));
    }

    private static HoldEdit Edit(string json) =>
        JsonSerializer.Deserialize<DevicePanelHoldUpdate>(json, Api)!.ToEdit(new Dictionary<Guid, Guid>());

    private static PanelHold OnGuestPage(Hold hold)
    {
        var wall = new Wall { Name = "Wall", Holds = [hold] };
        hold.WallPanelId = Guid.NewGuid();
        var page = new PublicGuestPage(wall, null, [], [], null!, null!, [], new Dictionary<Guid, string>(), null!);
        return page.OnPanel(hold.WallPanelId.Value).Single();
    }

    private static HoldsDocumentHold Bare(Hold hold) =>
        new(hold.Id, null, 0, 0, 0, hold.Radius, null, "Hand", null, false, false, false, null, null, null, null, Pull: null);
}
