// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>What the wall's page says about a scan on its way, and to whom.</summary>
public sealed class ScanProgressServiceTests
{
    [Theory]
    [InlineData(WallCaptureStatus.Received, ScanProgressStep.Received, true)]
    [InlineData(WallCaptureStatus.ProcessingQueued, ScanProgressStep.Queued, false)]
    [InlineData(WallCaptureStatus.Processing, ScanProgressStep.Processing, false)]
    [InlineData(WallCaptureStatus.ModelProposed, ScanProgressStep.ModelWaits, false)]
    [InlineData(WallCaptureStatus.Importing, ScanProgressStep.Importing, false)]
    [InlineData(WallCaptureStatus.ProcessingFailed, ScanProgressStep.Failed, true)]
    public async Task EveryStateOfTheScan_HasItsStep_AndOnlyAnAdminMayStart(WallCaptureStatus status, ScanProgressStep step, bool startable)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, status, error: "it broke");

        var admin = await s.ReadAsync();
        await s.ActAsAsync(WallRole.Member);
        var member = await s.ReadAsync();

        var reason = step == ScanProgressStep.Failed ? "it broke" : null;
        Assert.Equal(new ScanProgress(s.ScanId, step, true, null, reason, startable), admin);
        Assert.Equal(new ScanProgress(s.ScanId, step, true), member);
    }

    [Theory]
    [InlineData(RunnerFailureWords.TooFewPositions, true)]
    [InlineData(RunnerFailureWords.NoClearWall, true)]
    [InlineData(RunnerFailureWords.DoesNotFit, true)]
    [InlineData(RunnerFailureWords.FileMissing, true)]
    [InlineData(RunnerFailureWords.ScanRemoved, true)]
    [InlineData(RunnerFailureWords.PhotoNotPlaced, false)]
    [InlineData("the 3D runner shut down. " + RunnerFailureWords.Retry, false)]
    public async Task AFailedScan_IsStartedAgain_OnlyWhereThatCanHelp(string error, bool another)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.ProcessingFailed, error: error);

        var admins = (await s.ReadAsync())!;
        await s.ActAsAsync(WallRole.Member);
        var members = (await s.ReadAsync())!;

        Assert.Equal((!another, another), (admins.CanStart, admins.ScanAgain));
        Assert.Equal((false, false), (members.CanStart, members.ScanAgain));
    }

    [Fact]
    public async Task TheRemainingTime_IsShownWhereItIsKnown_AndOnlyThatScans()
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.Processing);
        s.Jobs.Add(Job(h.WallId, Guid.NewGuid(), 60));
        Assert.Null((await s.ReadAsync())!.SecondsLeft);

        s.Jobs.Add(Job(h.WallId, s.ScanId, 2400));

        Assert.Equal(2400, (await s.ReadAsync())!.SecondsLeft);
    }

    [Fact]
    public async Task AWallWithContent_TellsItsAdminsOnly()
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.Processing, newWall: false);
        Assert.False((await s.ReadAsync())!.FirstContent);

        await s.ActAsAsync(WallRole.Member);

        Assert.Null(await s.ReadAsync());
    }

    [Theory]
    [InlineData(GymRole.Admin, false, true)]
    [InlineData(GymRole.Moderator, true, true)]
    [InlineData(GymRole.Moderator, false, false)]
    public async Task AWallGuestWithAGymRole_SeesProgressForThatRole(GymRole role, bool newWall, bool shown)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.Received, newWall);
        await s.ActAsAsync(WallRole.Guest);
        await using (var db = h.CreateContext())
        {
            var gym = new Gym { Name = "Gym", Address = "Street 1", OwnerId = h.Owner.Id };
            db.Gyms.Add(gym);
            db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = h.ActingUser.Id, Role = role });
            (await db.Walls.SingleAsync(w => w.Id == h.WallId)).GymId = gym.Id;
            await db.SaveChangesAsync();
        }

        var expected = new ScanProgress(s.ScanId, ScanProgressStep.Received, newWall, CanStart: role == GymRole.Admin);
        Assert.Equal(shown ? expected : null, await s.ReadAsync());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task AFailureLongAgo_StaysOnANewWall_ButNotOnOneWithContent(bool newWall, bool shown)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.Draft, newWall);
        await s.AddScanAsync(WallCaptureStatus.ProcessingFailed, "old", DateTimeOffset.UtcNow - ScanProgressService.FailedShown - TimeSpan.FromHours(1));

        Assert.Equal(shown, await s.ReadAsync() is not null);
    }

    [Theory]
    [InlineData(true, 0, true)]
    [InlineData(true, 8, true)]
    [InlineData(false, 0, true)]
    [InlineData(false, 8, false)]
    public async Task ADroppedModel_IsNoFailure_AndGoesAfterAWeekWhereTheWallHasContent(bool newWall, int daysAgo, bool shown)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.Draft, newWall);
        var scan = await s.AddScanAsync(WallCaptureStatus.ProcessingFailed, "The proposed 3D model was discarded.", DateTimeOffset.UtcNow.AddDays(-daysAgo));

        var admin = await s.ReadAsync();
        await s.ActAsAsync(WallRole.Member);
        var member = await s.ReadAsync();

        Assert.Equal(shown ? new ScanProgress(scan, ScanProgressStep.ModelDropped, newWall, CanStart: true) : null, admin);
        Assert.Equal(newWall ? new ScanProgress(scan, ScanProgressStep.ModelDropped, true) : null, member);
    }

    [Fact]
    public async Task AModelThatWaits_ComesBeforeANewerScan()
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.ModelProposed);
        await s.AddScanAsync(WallCaptureStatus.Received, at: DateTimeOffset.UtcNow.AddHours(1));

        Assert.Equal((s.ScanId, ScanProgressStep.ModelWaits), ((await s.ReadAsync())!.ScanId, (await s.ReadAsync())!.Step));
    }

    [Fact]
    public async Task AGuestAndAStranger_AreToldNothing_AndAKioskHasNoButtonAndNoReason()
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.ProcessingFailed, error: "it broke");
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(_ => h.WallId);
        var tablet = await s.ReadAsync(kiosk);
        await s.ActAsAsync(WallRole.Guest);
        var guest = await s.ReadAsync();
        h.ActingUser = new User { Id = Guid.NewGuid(), Identifier = "stranger@test" };
        var stranger = await s.ReadAsync();

        Assert.Equal((false, (string?)null), (tablet!.CanStart, tablet.Reason));
        Assert.Null(guest);
        Assert.Null(stranger);
    }

    private static JobProgressItem Job(Guid wallId, Guid scanId, double left) => new()
    {
        Id = $"gpuScan:{scanId}", Kind = JobKinds.GpuScan, State = JobStates.Running, Stage = "processing", WallId = wallId, CaptureId = scanId,
        EtaSeconds = left, UpdatedAt = DateTimeOffset.UtcNow,
    };
}
