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
            [new WallMeasuredAngle("Main wall", 45, 44.3), new WallMeasuredAngle("Slab", 0, -8.0)],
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
    [InlineData(44.3, "44°, overhang")]
    [InlineData(64.5, "65°, steep overhang")]
    [InlineData(1.6, "vertical")]
    [InlineData(-2.4, "vertical")]
    [InlineData(-8.0, "8° slab")]
    [InlineData(88.0, "88°, roof")]
    public void Words_SayTheAngleAsTheAppDoes(double measured, string expected) =>
        Assert.Equal(expected, MeasuredAngleWords.Text(measured));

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
