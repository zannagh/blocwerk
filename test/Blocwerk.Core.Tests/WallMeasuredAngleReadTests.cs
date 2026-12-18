// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The wall page's measured-angle line: everyone who sees the wall page reads it (a member, the share link, the wall's
/// tablet, a visitor), nobody else does, update mode hides it, and a wall no scan measured shows nothing.
/// </summary>
public sealed class WallMeasuredAngleReadTests
{
    public static TheoryData<DraftViewer> Viewers => DraftExposureChecks.Viewers;

    [Theory]
    [MemberData(nameof(Viewers))]
    public async Task EveryoneWhoSeesTheWall_ReadsTheMeasuredSegments_InOrder(DraftViewer viewer)
    {
        using var h = new WallTestHarness();
        var s = await DraftExposureScenario.SeedAsync(h);
        await SeedSegmentsAsync(h);

        var angles = await s.Walls(viewer).GetMeasuredAnglesAsync(s.WallId, s.TokenFor(viewer));

        Assert.Equal(
            [new WallMeasuredAngle("Main wall", 45, 44.26), new WallMeasuredAngle("Slab", 0, -7.96)],
            angles);
    }

    [Fact]
    public async Task AStrangerAndAWrongToken_ReadNothing_AndAnAnonymousCallerIsSentToSignIn()
    {
        using var h = new WallTestHarness();
        var s = await DraftExposureScenario.SeedAsync(h);
        await SeedSegmentsAsync(h);

        Assert.Empty(await s.Walls(DraftViewer.ShareNonMember).GetMeasuredAnglesAsync(s.WallId));
        Assert.Empty(await s.Walls(DraftViewer.ShareAnonymous).GetMeasuredAnglesAsync(s.WallId, "not-the-token"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => s.Walls(DraftViewer.ShareAnonymous).GetMeasuredAnglesAsync(s.WallId));
    }

    [Fact]
    public async Task UpdateMode_HidesTheAngles_FromEveryoneButTheAdminWhoTurnedItOn()
    {
        using var h = new WallTestHarness();
        var s = await DraftExposureScenario.SeedAsync(h);
        await SeedSegmentsAsync(h);
        await using (var db = h.CreateContext())
        {
            var wall = await db.Walls.SingleAsync(w => w.Id == s.WallId);
            wall.UnderMaintenance = true;
            wall.MaintenanceByUserId = h.Owner.Id;
            await db.SaveChangesAsync();
        }

        Assert.Empty(await s.Walls(DraftViewer.Member).GetMeasuredAnglesAsync(s.WallId));
        Assert.Empty(await s.Walls(DraftViewer.ShareAnonymous).GetMeasuredAnglesAsync(s.WallId, DraftExposureScenario.Token));
        Assert.Equal(2, (await h.WallService.GetMeasuredAnglesAsync(s.WallId)).Count);
    }

    [Fact]
    public async Task AWallWithoutAScan_ReadsNothing()
    {
        using var h = new WallTestHarness();
        var s = await DraftExposureScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            db.WallSegments.Add(new WallSegment { WallId = h.WallId, Name = "Main wall", Angle = 45 });
            await db.SaveChangesAsync();
        }

        Assert.Empty(await s.Walls(DraftViewer.Member).GetMeasuredAnglesAsync(s.WallId));
    }

    [Theory]
    [InlineData(-10, "10° slab")]
    [InlineData(0, "vertical")]
    [InlineData(8, "8°, slight overhang")]
    [InlineData(45, "45°, overhang")]
    [InlineData(90, "90°, roof")]
    [InlineData(120, "120°")]
    [InlineData(1.6, "vertical")]
    [InlineData(-2.4, "vertical")]
    [InlineData(-2.5, "3° slab")]
    [InlineData(14.4, "14°, slight overhang")]
    [InlineData(20, "20°, gentle overhang")]
    [InlineData(64.5, "65°, steep overhang")]
    [InlineData(80, "80°, roof")]
    public void Words_FollowTheSignAndTheRange(double measured, string expected) =>
        Assert.Equal(expected, MeasuredAngleWords.Text(measured));

    [Fact]
    public void TheAngleIsRoundedOnce_FromWhatIsStored()
    {
        // 44.46 is 44 degrees. Rounded to a decimal first (44.5) and then again, it would read 45.
        Assert.Equal("44°, overhang", MeasuredAngleWords.Text(44.46));
        Assert.Equal("Wall angle: set 45° · measured 44°, overhang", MeasuredAngleWords.Line(new WallMeasuredAngle("Main wall", 45, 44.46), named: false));
    }

    [Fact]
    public void Line_NamesTheSegmentOnlyAmongSeveral()
    {
        var angle = new WallMeasuredAngle("Main wall", 45, 44.3);

        Assert.Equal("Wall angle: set 45° · measured 44°, overhang", MeasuredAngleWords.Line(angle, named: false));
        Assert.Equal("Main wall: set 45° · measured 44°, overhang", MeasuredAngleWords.Line(angle, named: true));
    }

    /// <summary>A measured wall, a measured slab, the floor (never shown) and a segment no scan measured.</summary>
    private static async Task SeedSegmentsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        db.WallSegments.AddRange(
            new WallSegment { WallId = h.WallId, Name = "Slab", Angle = 0, MeasuredAngle = -7.96, SortOrder = 2 },
            new WallSegment { WallId = h.WallId, Name = "Main wall", Angle = 45, MeasuredAngle = 44.26, SortOrder = 1 },
            new WallSegment { WallId = h.WallId, Name = "Floor", Angle = 90, MeasuredAngle = 89.0, Kind = WallSegmentKind.Floor, SortOrder = 3 },
            new WallSegment { WallId = h.WallId, Name = "Unmeasured", Angle = 20, SortOrder = 4 });
        await db.SaveChangesAsync();
    }
}
