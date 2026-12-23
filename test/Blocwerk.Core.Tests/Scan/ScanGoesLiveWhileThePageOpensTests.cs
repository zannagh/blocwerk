// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Jobs;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A first scan goes live by itself at any moment, also while somebody is opening the wall.</summary>
public sealed class ScanGoesLiveWhileThePageOpensTests
{
    private const string Empty = "This wall has no photo yet.";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheWallIsReadEmpty_AndTheScanIsLiveAMomentLater_ThePageShowsThePhotoWithoutAReload(bool goesLive)
    {
        await using var f = new CircuitCacheFixture();
        var h = f.Harness;
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            await db.Walls.ExecuteUpdateAsync(s => s.SetProperty(w => w.Photo, (byte[]?)null).SetProperty(w => w.PhotoContentType, (string?)null));
        }

        // The line asks for the first time after the page has read the wall: that is the moment.
        var real = new ScanProgressService(h.DbContextFactory, h.CurrentUser, Substitute.For<IJobProgressReader>(), Substitute.For<ICaptureFileStore>());
        var scans = Substitute.For<IScanProgressService>();
        var asked = 0;
        Exception? failed = null;
        scans.GetAsync(h.WallId, Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            if (++asked == 1 && goesLive)
            {
                // The line only logs a failed read, so a step of the test that throws has to be kept.
                failed = await Record.ExceptionAsync(() => GoLiveAsync(h));
            }

            return await real.GetAsync(h.WallId, CancellationToken.None);
        });
        scans.GenerationAsync(h.WallId, Arg.Any<CancellationToken>()).Returns(_ => real.GenerationAsync(h.WallId, CancellationToken.None));

        var html = await InBetweenGradesCardTests.RenderWallAsync(f, scans: scans);

        Assert.True(asked > 0, "the page did not ask for a scan");
        Assert.Null(failed);
        Assert.Equal(!goesLive, html.Contains(Empty, StringComparison.Ordinal));
        Assert.Equal(goesLive, html.Contains("class=\"wall-photo\"", StringComparison.Ordinal));
    }

    private static async Task GoLiveAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var wall = await db.Walls.SingleAsync(w => w.Id == h.WallId);
        (wall.Photo, wall.PhotoContentType, wall.CurrentGeneration) = ([1, 2, 3], "image/jpeg", 1);
        var panel = new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Photo = [1, 2, 3], PhotoContentType = "image/jpeg", Generation = 1 };
        db.AddRange(panel, new Hold { WallId = h.WallId, WallPanelId = panel.Id, X = 0.5, Y = 0.5, Radius = 0.02, Generation = 1, IsAutoDetected = true });
        await db.SaveChangesAsync();
    }
}
