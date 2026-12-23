// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.ModelCheck;

/// <summary>Why a person is asked about a scan's 3D model, on the page: it never claims to be sure when the scan's report is not.</summary>
public sealed class WallModelCheckDoubtTests
{
    private const string Sure = "The scan found these surfaces and is sure about all of them.";
    private const string MayMiss = "The scan found these surfaces, but it may not show all of the wall. Compare them with the real one.";

    [Theory]
    [InlineData("clear", Sure, null)]
    [InlineData("scan ends", MayMiss, null)]
    [InlineData("left out", MayMiss, "The scan left out a larger surface near the wall. If the wall goes on there, drop this model and scan again.")]
    [InlineData("incomplete", MayMiss, "The scan does not say what it left out. If a part of the wall is missing here, drop this model and scan again.")]
    [InlineData("warning", MayMiss, "Something new.")]
    [InlineData("no angle", "The scan found these surfaces, but not the wall's angle.", "The scan found no usable angle. Set it here.")]
    [InlineData("incomplete and no angle", MayMiss, "The scan found no usable angle. Set it here.")]
    [InlineData("left out and a piece", "It is not sure about the numbered pieces: say which belong to the wall.", "The scan left out a larger surface near the wall.")]
    public async Task EachReason_IsSaid(string reason, string intro, string? more)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h, reason);
        await using var page = await ModelCheckPage.OpenAsync(s);

        var text = await page.TextAsync();

        Assert.Contains(intro, text);
        Assert.Contains(more ?? string.Empty, text);
        Assert.Equal(reason == "clear", text.Contains(Sure));
        Assert.Equal(!reason.EndsWith("no angle", StringComparison.Ordinal), text.Contains("Measured by the scan"));
    }

    [Theory]
    [InlineData("Keep 25°", 25)]
    [InlineData("+", 26)]
    public async Task AnAngleTheScanDidNotFind_NeedsAnAnswer(string button, int angle)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h, "no angle");
        await using (var db = h.CreateContext())
        {
            (await db.Walls.SingleAsync(w => w.Id == s.WallId)).Angle = 25;
            await db.SaveChangesAsync();
        }

        await using var page = await ModelCheckPage.OpenAsync(s);
        await page.PressAsync("Looks right");
        Assert.Contains("Set the angle or keep it.", await page.TextAsync());
        Assert.Contains("The angle still needs your answer.", await page.TextAsync());
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);

        await page.PressAsync(button);
        await page.PressAsync("Looks right");

        Assert.Equal((WallCaptureStatus.Imported, angle), ((await s.Scan.CaptureAsync()).Status, (await s.WallAsync()).Angle));
    }

    /// <summary>The scan's model waits, with only this doubt in its report.</summary>
    private static async Task<FirstScanScenario> ProposedAsync(WallTestHarness h, string reason)
    {
        var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        await using var db = h.CreateContext();
        (await db.WallGeometryModels.IgnoreQueryFilters().SingleAsync(m => m.WallId == s.WallId)).Json = ScanCreatedModelSample.Clear(root => Doubt(root, reason));
        await db.SaveChangesAsync();
        return s;
    }

    private static void Doubt(JsonObject root, string reason)
    {
        var report = root["quality"]!["scan"]!.AsObject();
        switch (reason)
        {
            case "scan ends":
                (report["edges"]![1]!["kind"], report["edges"]![1]!["sure"]) = ("coverageEnd", false);
                break;
            case "left out" or "left out and a piece":
                report["leftOut"]!.AsArray().Add(new JsonObject { ["reason"] = "clutter", ["areaM2"] = 1.2 });
                if (reason != "left out")
                {
                    report["unsure"] = JsonNode.Parse(ScanCreatedModelSample.Json)!["quality"]!["scan"]!["unsure"]!.DeepClone();
                }

                break;
            case "incomplete":
                report.Remove("leftOut");
                break;
            case "warning":
                root["quality"]!["checks"]!["warnings"]!.AsArray().Add("something new");
                break;
            case "no angle" or "incomplete and no angle":
                if (reason != "no angle")
                {
                    report.Remove("leftOut");
                }

                root["segments"]![0]!["measuredAngleDeg"] = null;
                root["segments"]![0]!["facets"]![0]!["measuredAngleDeg"] = null;
                break;
        }
    }
}
