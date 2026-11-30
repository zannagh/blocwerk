// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The wall's "3D scan updates" switch: off by default, and off it takes no part of a package.</summary>
public class WallScanSwitchTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AWallThatNeverSwitchedItOn_TakesNoPackage()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await h.SeedWallAsync();

        var refused = await Assert.ThrowsAsync<ScanUploadException>(
            () => s.Service.BeginAsync(h.WallId, ScanPackageBuilder.Build(h.WallId).Manifest, None));

        Assert.Equal(ScanUploadException.Conflict, refused.StatusCode);
        Assert.Contains("3D scan updates", refused.Message, StringComparison.Ordinal);
        Assert.Equal(WallUpdateMode.Panels, (await s.Modes.GetAsync(h.WallId)).Mode);
    }

    [Fact]
    public async Task SwitchedOffDuringAnUpload_FilesAndCommitAreRefused_UntilItIsOnAgain()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanPackageBuilder.Build(h.WallId);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        await s.PutMissingAsync(begun, files, limit: begun.Missing.Count - 1);
        await s.Modes.SetAsync(h.WallId, WallUpdateMode.Panels);
        var last = begun.Missing[^1];

        var put = await Assert.ThrowsAsync<ScanUploadException>(() => s.PutAsync(begun.ScanId, last, files[last]));
        var commit = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.CommitAsync(h.WallId, begun.ScanId, None));

        Assert.All(new[] { put, commit }, e => Assert.Contains("3D scan updates", e.Message, StringComparison.Ordinal));
        await s.Modes.SetAsync(h.WallId, WallUpdateMode.Scan);
        await s.PutAsync(begun.ScanId, last, files[last]);
        Assert.Equal(ScanUploadState.Received, (await s.Service.CommitAsync(h.WallId, begun.ScanId, None)).Status);
    }

    [Fact]
    public async Task AReceivedScan_StillAnswersItsCommit_WithTheSwitchOff()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var manifest = await s.ReceiveAsync();
        await s.Modes.SetAsync(h.WallId, WallUpdateMode.Panels);

        var again = await s.Service.CommitAsync(h.WallId, manifest.ScanId!.Value, None);

        Assert.Equal(ScanUploadState.Received, again.Status);
    }
}
