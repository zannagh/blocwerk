// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.ModelCheck;

/// <summary>What the page that checks a scan's 3D model is told: by whom it is opened, and what became of the model.</summary>
public sealed class ScanModelCheckTests
{
    [Theory]
    [InlineData("owner")]
    [InlineData("admin")]
    [InlineData("gym admin")]
    public async Task AnAdminOfTheWall_GetsTheModel(string who)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await ScanConfirmRightsTests.BecomeAsync(h, s.WallId, who);

        var check = await ReadAsync(s);

        var wall = await s.WallAsync();
        Assert.Equal((ScanModelCheckState.Waits, wall.Name, wall.Angle, true, false), (check.State, check.WallName, check.WallAngle, check.FirstContent, check.OpenUpdate));
        Assert.Equal(["u0"], check.Proposal!.Unsure.Select(u => u.Id));
    }

    [Fact]
    public async Task AnAdministratorOfTheInstallation_IsToldNothingElse()
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await ScanConfirmRightsTests.BecomeAsync(h, s.WallId, "installation admin");

        Assert.Equal(new ScanModelCheck(ScanModelCheckState.NotWallAdmin), await ReadAsync(s));
    }

    [Theory]
    [InlineData("moderator")]
    [InlineData("member")]
    [InlineData("outsider")]
    public async Task AnyoneElse_IsRefused_AsForAWallThatIsNotThere(string who)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await ScanConfirmRightsTests.BecomeAsync(h, s.WallId, who);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ReadAsync(s));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Scan.Service.GetModelCheckAsync(Guid.NewGuid(), s.Scan.ScanId, CancellationToken.None));
    }

    [Theory]
    [InlineData(WallCaptureStatus.Importing, null, ScanModelCheckState.Confirmed)]
    [InlineData(WallCaptureStatus.Imported, null, ScanModelCheckState.Confirmed)]
    [InlineData(WallCaptureStatus.ProcessingQueued, null, ScanModelCheckState.Processing)]
    [InlineData(WallCaptureStatus.Processing, null, ScanModelCheckState.Processing)]
    [InlineData(WallCaptureStatus.ProcessingFailed, WallScanProcessService.DiscardedReason, ScanModelCheckState.Dropped)]
    [InlineData(WallCaptureStatus.ProcessingFailed, "It broke.", ScanModelCheckState.None)]
    [InlineData(WallCaptureStatus.Received, null, ScanModelCheckState.None)]
    [InlineData(WallCaptureStatus.Draft, null, ScanModelCheckState.Gone)]
    public async Task WhatBecameOfTheModel_IsRead_WithoutTheModel(WallCaptureStatus status, string? error, ScanModelCheckState state)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await using (var db = h.CreateContext())
        {
            var scan = await db.WallCaptures.SingleAsync(c => c.Id == s.Scan.ScanId);
            (scan.Status, scan.Error) = (status, error);
            await db.SaveChangesAsync();
        }

        var check = await ReadAsync(s);

        Assert.Equal((state, true, (ScanModelProposal?)null), (check.State, check.WallName is not null, check.Proposal));
    }

    [Fact]
    public async Task AScanThatFailedBeforeItMadeAModel_HasNoneToCheck()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);
        await using (var db = h.CreateContext())
        {
            var scan = await db.WallCaptures.SingleAsync(c => c.Id == s.Scan.ScanId);
            (scan.Status, scan.Error) = (WallCaptureStatus.ProcessingFailed, "It broke.");
            await db.SaveChangesAsync();
        }

        Assert.Equal(ScanModelCheckState.None, (await ReadAsync(s)).State);
    }

    [Fact]
    public async Task AConfirmedModelWhoseImportFailed_IsSaidToHaveFailed()
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await s.ConfirmAsync();
        await using (var db = h.CreateContext())
        {
            var scan = await db.WallCaptures.SingleAsync(c => c.Id == s.Scan.ScanId);
            (scan.Status, scan.Error) = (WallCaptureStatus.ProcessingFailed, "It broke.");
            await db.SaveChangesAsync();
        }

        Assert.Equal(ScanModelCheckState.ImportFailed, (await ReadAsync(s)).State);
    }

    [Fact]
    public async Task AnotherWallsScan_IsNotThere()
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);

        Assert.Equal(ScanModelCheckState.Gone, (await s.Scan.Service.GetModelCheckAsync(s.WallId, Guid.NewGuid(), CancellationToken.None)).State);
    }

    [Fact]
    public async Task AnotherActiveModel_AnOpenUpdateAndAWallWithContent_AreSaid()
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await using (var db = h.CreateContext())
        {
            db.WallGeometryModels.Add(new WallGeometryModel { WallId = s.WallId, Json = "{}", Source = "test", IsActive = true });
            db.WallUpdateSessions.Add(new WallUpdateSession { WallId = s.WallId, StagedGeneration = 1, CreatedByUserId = h.Owner.Id, Status = WallUpdateSessionStatus.Open });
            db.Boulders.Add(new Boulder { WallId = s.WallId, Name = "Boulder", CreatedByUserId = h.Owner.Id });
            await db.SaveChangesAsync();
        }

        var check = await ReadAsync(s);

        Assert.Equal((ScanModelCheckState.WallHasOther, false, true), (check.State, check.FirstContent, check.OpenUpdate));
        Assert.NotNull(check.Proposal);
    }

    private static Task<ScanModelCheck> ReadAsync(FirstScanScenario s) => s.Scan.Service.GetModelCheckAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

    private static async Task<FirstScanScenario> ProposedAsync(WallTestHarness h)
    {
        var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        return s;
    }
}
