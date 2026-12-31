// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Tests.Scan;
using Microsoft.EntityFrameworkCore;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Tests.Scan.Runners;

namespace Blocwerk.Core.Tests;

/// <summary>A phone scan of a wall with the switch goes to nobody else's runner, a site admin's shared one included.</summary>
public class OwnRunnersOnlyScanTests
{
    [Fact]
    public async Task ASiteAdminsSharedRunner_NeitherClaimsTheScan_NorHasARoleForTheWall()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "none");
        var installation = runners["installation"];
        await ScanJobSeed.CanProcessScansAsync(h, installation);
        await ScanJobSeed.AddAsync(f, h.WallId);
        await OwnOnlySwitch.SetAsync(h, h.WallId);

        Assert.Null(await f.Queue.TryClaimAsync(installation, null, CancellationToken.None));
        await using var db = h.CreateContext();
        Assert.Equal(ScanRunnerRole.None, await f.Queue.ScanRoleAsync(db, installation.Id, h.WallId, CancellationToken.None));
    }

    [Fact]
    public async Task AScanOfAWallWithHolds_IsRefused_BeforeAByteIsUploaded()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, _) = ScanPackageBuilder.Build(h.WallId);
        await OwnOnlySwitch.SetAsync(h, h.WallId);

        var early = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.EnsureMayBeginAsync(h.WallId, CancellationToken.None));
        await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.BeginAsync(h.WallId, manifest, CancellationToken.None));

        Assert.Equal(OwnRunnersOnlyException.NoPhoneScan, early.Message);
        await using var db = h.CreateContext();
        Assert.False(await db.WallCaptures.AnyAsync());
    }
}
