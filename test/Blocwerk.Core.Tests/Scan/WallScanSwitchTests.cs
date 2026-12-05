// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>Every wall takes 3D scans: there is no switch to turn on first, and the former setting changes nothing.</summary>
public class WallScanSwitchTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AWallNobodySwitchedAnythingOn_TakesAPackage()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await h.SeedWallAsync();
        var (manifest, files) = ScanPackageBuilder.Build(h.WallId);

        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        await s.PutMissingAsync(begun, files);

        Assert.Equal(ScanUploadState.Received, (await s.Service.CommitAsync(h.WallId, begun.ScanId, None)).Status);
        Assert.Equal(WallUpdateModeService.Always, await s.Modes.GetAsync(h.WallId));
    }

    [Fact]
    public async Task SettingTheFormerSwitchToPanels_DuringAnUpload_ChangesNothing()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await h.SeedWallAsync();
        var (manifest, files) = ScanPackageBuilder.Build(h.WallId);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        await s.PutMissingAsync(begun, files, limit: begun.Missing.Count - 1);

        var answer = await s.Modes.SetAsync(h.WallId, WallUpdateMode.Panels);

        Assert.Equal(WallUpdateModeService.Always, answer);
        var last = begun.Missing[^1];
        await s.PutAsync(begun.ScanId, last, files[last]);
        Assert.Equal(ScanUploadState.Received, (await s.Service.CommitAsync(h.WallId, begun.ScanId, None)).Status);
    }
}
