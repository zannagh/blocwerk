// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The manifest is kept as sent, members the server does not read included.</summary>
public class WallScanManifestStorageTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task TheStoredManifest_IsTheTextSent_ThroughResumeAndCommit()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanRawPackage.Build(h.WallId);
        var sent = WithUnknownMembers(manifest);

        var begun = await s.Service.BeginAsync(h.WallId, sent, None);
        Assert.Equal(sent, await StoredAsync(h, begun.ScanId));
        await s.PutMissingAsync(await s.Service.BeginAsync(h.WallId, sent, None), files);
        await s.Service.CommitAsync(h.WallId, begun.ScanId, None);

        Assert.Equal(sent, await StoredAsync(h, begun.ScanId));
    }

    [Fact]
    public async Task AReceivedScan_TakesTheSameJsonSpacedAnew_ButNotAChangedUnknownMember()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanRawPackage.Build(h.WallId);
        var sent = WithUnknownMembers(manifest);
        var begun = await s.Service.BeginAsync(h.WallId, sent, None);
        await s.PutMissingAsync(begun, files);
        await s.Service.CommitAsync(h.WallId, begun.ScanId, None);

        var spaced = JsonNode.Parse(sent)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        Assert.Equal(ScanUploadState.Received, (await s.Service.BeginAsync(h.WallId, spaced, None)).Status);
        var changed = sent.Replace("gravity", "camera", StringComparison.Ordinal);
        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.BeginAsync(h.WallId, changed, None));

        Assert.Equal(ScanUploadException.Conflict, refused.StatusCode);
    }

    private static string WithUnknownMembers(ScanManifest manifest)
    {
        var json = JsonNode.Parse(manifest.ToJson())!.AsObject();
        json["capture"] = new JsonObject { ["worldAlignment"] = "gravity", ["imuIntervalSeconds"] = 0.01 };
        json["frames"]![0]!.AsObject()["somethingNew"] = 7;
        return json.ToJsonString();
    }

    private static async Task<string> StoredAsync(WallTestHarness h, Guid scanId)
    {
        await using var db = h.CreateContext();
        return await db.WallScans.IgnoreQueryFilters().Where(x => x.CaptureId == scanId).Select(x => x.ManifestJson).SingleAsync();
    }
}
