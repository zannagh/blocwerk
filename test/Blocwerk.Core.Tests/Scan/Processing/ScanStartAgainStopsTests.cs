// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Starting again deletes only what the first scan brought; anything else that would be lost stops it and is named.</summary>
public sealed class ScanStartAgainStopsTests
{
    [Fact]
    public async Task ANeighbourPhotoAddedByHand_StopsIt_WhileItWaitsAndOnceItIsConfirmed()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        h.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns([new DetectedHold(0.5, 0.5, 0.02, null, 0.9)]);
        var panels = new WallPanelService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);

        await panels.StagePanelAsync(s.WallId, 0, 1, PanelCropFixture.Jpeg(40, 30), "image/jpeg");
        await AssertStoppedAsync(h, s, StartAgainStops.UnconfirmedPhoto);

        await panels.ConfirmPanelAsync(s.WallId, await PanelAboveAsync(h, s.WallId), [], []);
        await AssertStoppedAsync(h, s, StartAgainStops.PhotosAdded(1));
    }

    [Fact]
    public async Task APhotoPutInPlaceOfTheScans_StopsIt()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        h.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).Returns([]);

        await h.WallService.UploadPhotoAsync(s.WallId, PanelCropFixture.Jpeg(40, 30), "image/jpeg");

        await AssertStoppedAsync(h, s, StartAgainStops.PhotoChanged);
    }

    [Fact]
    public async Task AHoldAddedByHand_StopsIt_UntilItIsDeleted_AndAnEditedOneDoesNot()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        var added = await h.WallService.AddHoldAsync(s.WallId, 0.31, 0.32, 0.02, null);
        await AssertStoppedAsync(h, s, StartAgainStops.HoldsAdded(1));

        await using (var db = h.CreateContext())
        {
            await db.Holds.Where(x => x.Id == added.Id).ExecuteDeleteAsync();
            var edited = await db.Holds.FirstAsync(x => x.WallId == s.WallId);
            (edited.Color, edited.X) = ("red", 0.4);
            await db.SaveChangesAsync();
        }

        Assert.Null((await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None))!.Stopped);
        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);
        await ScanStartAgainTests.AssertEmptyAsync(h, s);
    }

    [Theory]
    [InlineData(WallCaptureStatus.Queued, null)]
    [InlineData(WallCaptureStatus.Splatting, null)]
    [InlineData(WallCaptureStatus.Succeeded, CaptureTextureOutcome.RerenderMark + "job")]
    public async Task APhotoCaptureAtWork_StopsIt(WallCaptureStatus status, string? texturesJob)
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        await using (var db = h.CreateContext())
        {
            db.WallCaptures.Add(new WallCapture { WallId = s.WallId, CreatedByUserId = h.Owner.Id, Status = status, TexturesJobId = texturesJob });
            await db.SaveChangesAsync();
        }

        await AssertStoppedAsync(h, s, StartAgainStops.Capture);
    }

    [Fact]
    public async Task AnUpdateThatCouldNotBeRecorded_StopsIt()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.WallUpdateRecords.SingleAsync(r => r.WallId == s.WallId)).AfterJson = null;
            await db.SaveChangesAsync();
        }

        await AssertStoppedAsync(h, s, StartAgainStops.NotRecorded);
    }

    [Fact]
    public async Task ASegmentAPersonMadeAndTiedToTheModel_Stays()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        var own = new WallSegment { WallId = s.WallId, Name = "Own", MarkerSegmentIndex = 0 };
        await using (var db = h.CreateContext())
        {
            Assert.True(await db.WallSegments.AnyAsync(x => x.WallId == s.WallId));
            db.WallSegments.Add(own);
            await db.SaveChangesAsync();
        }

        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

        await using var after = h.CreateContext();
        Assert.Equal([own.Id], await after.WallSegments.Where(x => x.WallId == s.WallId).Select(x => x.Id).ToListAsync());
    }

    /// <summary>
    /// Deleting a panel or a hold takes the rows below with it. A new table that hangs on one of them turns this red: decide
    /// first whether a person can put something there that starting again has to stop for, then add it.
    /// </summary>
    [Fact]
    public void EverythingThatGoesWithAPanelOrAHold_IsKnown()
    {
        using var h = new WallTestHarness();
        using var db = h.CreateContext();
        var going = new[] { typeof(WallPanel), typeof(Hold), typeof(WallLookOverFinding), typeof(WallSegment) }
            .SelectMany(t => db.Model.FindEntityType(t)!.GetReferencingForeignKeys())
            .Where(k => k.DeleteBehavior == DeleteBehavior.Cascade)
            .Select(k => k.DeclaringEntityType.ClrType.Name)
            .Distinct().Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                nameof(WallMarkerObservation), nameof(WallPanelCrop), nameof(WallScanZoom), nameof(WallUpdateException), nameof(WallUpdateHoldDecision),
                nameof(WallUpdateNeighbourDecision), nameof(WallUpdateRelocationProposal), nameof(WallUpdateReviewAnswer), nameof(WallUpdateShapeProposal),
            ],
            going);
    }

    private static async Task<Guid> PanelAboveAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        return await db.WallPanels.Where(p => p.WallId == wallId && p.Row == 1).Select(p => p.Id).SingleAsync();
    }

    private static async Task AssertStoppedAsync(WallTestHarness h, FirstScanScenario s, string reason)
    {
        var before = await CountAsync(h, s.WallId);
        Assert.Equal(reason, (await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None))!.Stopped);
        var ex = await Assert.ThrowsAsync<ScanUploadException>(
            () => s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None));
        Assert.Equal(reason, ex.Message);
        Assert.Equal(before, await CountAsync(h, s.WallId));
    }

    private static async Task<(int Panels, int Holds)> CountAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        return (await db.WallPanels.CountAsync(p => p.WallId == wallId), await db.Holds.CountAsync(x => x.WallId == wallId));
    }
}
