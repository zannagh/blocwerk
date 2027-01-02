// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.LeftOut;

/// <summary>A left-out piece moves along with the corrections made since the scan.</summary>
public class WallLeftOutCorrectionTests
{
    [Fact]
    public async Task CorrectingFirst_AndAddingThen_GivesTheSurface_OfAddingFirst_AndCorrectingThen()
    {
        using var corrected = new WallTestHarness();
        var first = await LeftOutScenario.SeedAsync(corrected, Leaning());
        await CorrectAsync(corrected, first);
        var piece = Assert.Single((await first.Service(corrected).GetAsync(corrected.WallId))!.Pieces);
        await first.Service(corrected).AddAsync(corrected.WallId, "u0", (await LeftOutScenario.ActiveAsync(corrected)).Id);

        using var added = new WallTestHarness();
        var second = await LeftOutScenario.SeedAsync(added, Leaning());
        await second.AddAsync(added);
        await CorrectAsync(added, second);

        var a = await FacetAsync(corrected);
        var b = await FacetAsync(added);
        Same(b.Origin!, a.Origin!);
        Same(b.U!, a.U!);
        Same(b.V!, a.V!);
        Same(b.Normal!, a.Normal!);
        Assert.Equal(b.ExtentMm!.Value.AMax, a.ExtentMm!.Value.AMax, 1);
        Assert.Equal(b.MeasuredAngleDeg!.Value, a.MeasuredAngleDeg!.Value, 2);
        Assert.Equal(b.YawDeg!.Value, a.YawDeg!.Value, 2);
        Assert.Equal(a.ExtentMm!.Value.AMax, piece.Facet.WidthMm, 0);
        Assert.NotEqual(1000, piece.Facet.WidthMm);
    }

    [Fact]
    public async Task ADroppedAddedPiece_IsOfferedAgain_AndCanBeAddedAgain()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        await s.AddAsync(h);
        await s.Service(h).DropSurfaceAsync(h.WallId, "u0");

        var state = (await s.Service(h).GetAsync(h.WallId))!;
        var name = await s.Service(h).AddAsync(h.WallId, "u0", state.ModelId);

        Assert.Equal("Surface 2", name);
        await using var db = h.CreateContext();
        Assert.Equal(3, await db.WallSegments.CountAsync(x => x.WallId == h.WallId));
    }

    [Fact]
    public async Task AChainThatCannotBeFollowed_IsRefused()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        await s.Service(h).DropSurfaceAsync(h.WallId, "1");
        await using (var db = h.CreateContext())
        {
            db.WallGeometryModels.Remove(await db.WallGeometryModels.SingleAsync(m => m.Id == s.ModelId));
            await db.SaveChangesAsync();
        }

        var state = (await s.Service(h).GetAsync(h.WallId))!;
        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => s.Service(h).AddAsync(h.WallId, "u0", state.ModelId));

        Assert.Equal(LeftOutBlock.UnknownChanges, state.Block);
        Assert.Equal(LeftOutWords.Sentence(LeftOutBlock.UnknownChanges), refusal.Message);
    }

    /// <summary>Levelled on the kickboard, then made 10 % or so larger from two points of a photo.</summary>
    private static async Task CorrectAsync(WallTestHarness h, LeftOutScenario s)
    {
        await s.Service(h).SetVerticalSurfaceAsync(h.WallId, "1");
        await s.Service(h).MakeSizesExactAsync(h.WallId, new CaptureScaleReference(1, [1000, 750], [1600, 750], 2200));
    }

    /// <summary>The sample with its kickboard leaning by 3 degrees: levelling it then turns the wall about a point away from the origin.</summary>
    private static string Leaning()
    {
        var root = JsonNode.Parse(LeftOutScenario.Model)!;
        var kickboard = root["segments"]![1]!["facets"]![0]!;
        var (sin, cos) = Math.SinCos(3 * Math.PI / 180);
        kickboard["v"] = new JsonArray(0.0, -sin, cos);
        kickboard["normal"] = new JsonArray(0.0, cos, sin);
        return root.ToJsonString();
    }

    private static async Task<WallGeometryFacet> FacetAsync(WallTestHarness h) =>
        WallGeometryDocument.Parse((await LeftOutScenario.ActiveAsync(h)).Json)!.FindFacet("u0")!.Value.Facet;

    private static void Same(double[] expected, double[] actual) => WallGeometryModelTransformerTests.AssertClose(expected, actual, 2e-1);
}
