// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>"Empty this wall and start again" on a wall whose only content is its first scan.</summary>
public sealed class ScanStartAgainTests
{
    [Fact]
    public async Task TheWallIsEmptyAgain_AndTheSameScanCanMakeItOnceMore()
    {
        using var h = new WallTestHarness();
        using var s = await AppliedAsync(h);
        var job = (await s.Scan.JobAsync()).Id;
        var offer = await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None);
        Assert.Equal((s.Scan.ScanId, 2, 22, (int?)17), (offer!.ScanId, offer.Panels, offer.Holds, offer.Angle));

        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

        await AssertEmptyAsync(h, s);
        Assert.Equal(17, (await s.WallAsync()).Angle);
        Assert.Null(await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None));

        // Retry proposes the kept result again, without a new run, and the wall is made as before.
        Assert.Equal(job, await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None));
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
        await ConfirmAndApplyAsync(s);
        Assert.Equal((22, 1), ((await s.LiveHoldsAsync()).Count, (await s.WallAsync()).CurrentGeneration));
        Assert.NotNull(await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None));
    }

    [Fact]
    public async Task ATrainingPhotoOfTheWall_IsTakenBack()
    {
        using var h = new WallTestHarness();
        using var s = await AppliedAsync(h);
        await using var db = h.CreateContext();
        var panel = await db.WallPanels.Where(p => p.WallId == s.WallId).Select(p => p.Id).FirstAsync();
        db.TrainingProjects.Add(new TrainingProject { OwnerUserId = h.Owner.Id, SourceWallId = s.WallId, SourcePanelId = panel });
        await db.SaveChangesAsync();

        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

        Assert.False(await db.TrainingProjects.AnyAsync());
    }

    [Fact]
    public async Task TheWallPagesLine_SaysThatTheWallWasStartedAgain_NotThatTheScanFailed()
    {
        using var h = new WallTestHarness();
        using var s = await AppliedAsync(h);
        var line = new ScanLineScenario(h, s.Scan);
        Assert.Null(await line.ReadAsync());

        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

        Assert.Equal(new ScanProgress(s.Scan.ScanId, ScanProgressStep.StartedAgain, true, CanStart: true), await line.ReadAsync());
        await line.ActAsMemberAsync();
        Assert.Equal(new ScanProgress(s.Scan.ScanId, ScanProgressStep.StartedAgain, true), await line.ReadAsync());
    }

    [Fact]
    public async Task PhotosOnTheWrongPanels_CanBeSwapped()
    {
        using var h = new WallTestHarness();
        using var s = await AppliedAsync(h);
        var job = (await s.Scan.JobAsync()).Id;
        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

        ScanPanelPhoto[] swapped = [new(FirstScanScenario.RightPhoto, 0, 0), new(ScanImportScenario.Photo, 1, 0)];
        var next = await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, swapped, CancellationToken.None);

        Assert.NotEqual(job, next);
        Assert.Equal(WallCaptureStatus.ProcessingQueued, (await s.Scan.CaptureAsync()).Status);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ABoulder_AlsoADraftOrAnArchivedOne_KeepsTheWall(bool draft, bool archived)
    {
        using var h = new WallTestHarness();
        using var s = await AppliedAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Boulders.Add(new Boulder { WallId = s.WallId, Name = "First", CreatedByUserId = h.Owner.Id, Generation = 1, IsDraft = draft, IsArchived = archived });
            await db.SaveChangesAsync();
        }

        await AssertRefusedAsync(s, StartAgainStops.Boulder);
    }

    [Fact]
    public async Task AnOpenUpdate_HasToBeFinishedFirst()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        await s.ConfirmAsync();

        var ex = await Assert.ThrowsAsync<ScanUploadException>(() => s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None));
        Assert.Equal(StartAgainStops.OpenUpdate, ex.Message);
        Assert.Equal(StartAgainStops.OpenUpdate, (await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None))!.Stopped);
        Assert.True((await s.RunAsync()).Status <= WallRefreshStatus.Applying);
    }

    [Fact]
    public async Task AnAngleSetSince_Stays()
    {
        using var h = new WallTestHarness();
        using var s = await AppliedAsync(h);
        await SetAngleAsync(h, s, 42);

        Assert.Null((await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None))!.Angle);
        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

        Assert.Equal(42, (await s.WallAsync()).Angle);
    }

    [Fact]
    public async Task AMember_MayNot()
    {
        using var h = new WallTestHarness();
        using var s = await AppliedAsync(h);
        await using (var db = h.CreateContext())
        {
            var member = new User { Identifier = "member@test", DisplayName = "Member" };
            db.AddRange(member, new WallMember { WallId = s.WallId, UserId = member.Id, Role = WallRole.Member });
            await db.SaveChangesAsync();
            h.ActingUser = member;
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None));
        Assert.Equal(22, (await s.LiveHoldsAsync()).Count);
    }

    /// <summary>A wall with a typed angle of 17 degrees, made by its first scan, with one question left for the look-over.</summary>
    internal static async Task<FirstScanScenario> AppliedAsync(WallTestHarness h)
    {
        var s = await FirstScanScenario.CreateAsync(h, new OneUnsurePairMatcher());
        await SetAngleAsync(h, s, 17);
        await s.ProposeAsync();
        await ConfirmAndApplyAsync(s);
        return s;
    }

    private static async Task ConfirmAndApplyAsync(FirstScanScenario s)
    {
        await s.ConfirmAsync();
        var run = await s.RunAsync();
        run = await s.WorkAsync(run.Id);
        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);
    }

    private static async Task SetAngleAsync(WallTestHarness h, FirstScanScenario s, int angle)
    {
        await using var db = h.CreateContext();
        (await db.Walls.FirstAsync(w => w.Id == s.WallId)).Angle = angle;
        await db.SaveChangesAsync();
    }

    private static async Task AssertRefusedAsync(FirstScanScenario s, string reason)
    {
        // On a wall in use nothing is offered and nothing is explained.
        Assert.Null(await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None));
        var ex = await Assert.ThrowsAsync<ScanUploadException>(
            () => s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None));
        Assert.Equal(reason, ex.Message);
        Assert.Equal((22, 1), ((await s.LiveHoldsAsync()).Count, (await s.WallAsync()).CurrentGeneration));
    }

    internal static async Task AssertEmptyAsync(WallTestHarness h, FirstScanScenario s)
    {
        Assert.True(await s.Runs.IsFirstSetupAsync(s.WallId));
        var wall = await s.WallAsync();
        Assert.Equal((0, null, null, null), (wall.CurrentGeneration, wall.Photo, wall.PhotoSha256, wall.LookOverPendingSince));
        await using var db = h.CreateContext();
        Assert.Equal(0, await db.Holds.IgnoreQueryFilters().CountAsync(x => x.WallId == s.WallId));
        Assert.Equal(0, await db.WallPanels.IgnoreQueryFilters().CountAsync(x => x.WallId == s.WallId));
        Assert.Equal(0, await db.HoldLinks.CountAsync(x => x.WallId == s.WallId));
        Assert.Equal(0, await db.WallLookOverFindings.CountAsync(x => x.WallId == s.WallId));
        Assert.Equal(0, await db.WallSegments.CountAsync(x => x.WallId == s.WallId));
        Assert.False(await db.WallGeometryModels.AnyAsync(x => x.WallId == s.WallId && x.IsActive));
    }
}
