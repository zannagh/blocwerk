// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The free-disk margin of scan uploads, and the bytes a failed scan keeps against its uploader.</summary>
public class ScanDiskMarginTests
{
    private const long Gib = 1024L * 1024 * 1024;

    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(null, 60)]
    [InlineData("", 60)]
    [InlineData("0", 0)]
    [InlineData("120", 120)]
    public void TheMargin_IsASetting_SixtyGibByDefault(string? value, long gib) =>
        Assert.Equal(gib * Gib, ScanUploadOptions.Bind(Configuration(value)).MinFreeDiskBytes);

    [Theory]
    [InlineData("-1")]
    [InlineData("2.5")]
    [InlineData("lots")]
    public void AMarginThatIsNoWholeNumberFromZero_IsRefused(string value)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => ScanUploadOptions.Bind(Configuration(value)));

        Assert.Contains("SCAN__MINFREEDISKGB", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    public async Task ABegin_NeedsThePackageAndTheMarginFree(long spare, bool taken)
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanPackageBuilder.Build(h.WallId);
        var package = files.Values.Sum(f => (long)f.Length);
        s.Service.FreeSpace = () => (60 * Gib) + package + spare;

        var begin = () => s.Service.BeginAsync(h.WallId, manifest, None);

        if (taken)
        {
            Assert.Equal(ScanUploadState.Uploading, (await begin()).Status);
            return;
        }

        var refused = await Assert.ThrowsAsync<ScanUploadException>(begin);
        Assert.Equal(ScanUploadException.Conflict, refused.StatusCode);
        Assert.Contains("Try again later, or contact the administrator.", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(WallCaptureStatus.ProcessingFailed, false, true)]
    [InlineData(WallCaptureStatus.ProcessingFailed, true, false)]
    [InlineData(WallCaptureStatus.Imported, false, false)]
    public async Task AFailedScan_CountsAgainstTheUsersBytes_UntilItsRawFilesAreGone(
        WallCaptureStatus status, bool rawRemoved, bool counts)
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await p.SetStatusAsync(scanId, status);
        if (rawRemoved)
        {
            ScanRawFiles.Delete(p.Scans.Storage, scanId, DateTimeOffset.UtcNow);
        }

        var next = ScanPackageBuilder.Build(h.WallId).Manifest;
        var package = next.Files!.Sum(f => f.Bytes!.Value);

        // Over the first scan's own store, where its removal marks are.
        var service = new WallScanService(
            h.DbContextFactory, h.CurrentUser, p.Scans.Files, NullLogger<WallScanService>.Instance,
            options: new ScanUploadOptions { MaxBytesPerUser = package, MinFreeDiskBytes = 0 });
        var begin = () => service.BeginAsync(h.WallId, next, None);

        if (counts)
        {
            var refused = await Assert.ThrowsAsync<ScanUploadException>(begin);
            Assert.Contains("waiting or failed scans", refused.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(ScanUploadState.Uploading, (await begin()).Status);
        }
    }

    private static IConfiguration Configuration(string? value) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:Scan:MinFreeDiskGb"] = value })
            .Build();
}
