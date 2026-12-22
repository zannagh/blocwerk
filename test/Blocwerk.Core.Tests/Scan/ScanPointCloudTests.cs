// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Retention;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// The scan's cleaned point cloud from the pipeline's output: checked, kept in the scan's folder in place of an earlier
/// one, recorded on the scan, and never taken by retention.
/// </summary>
public sealed class ScanPointCloudTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-cloud", Guid.NewGuid().ToString("N"));
    private readonly WallTestHarness h = new();
    private readonly FileSystemCaptureFileStore files;
    private Guid wallId;
    private Guid scanId;

    public ScanPointCloudTests()
    {
        var settings = new BlocwerkSettings();
        settings.WallImage.StoragePath = Path.Combine(dir, "store");
        files = new FileSystemCaptureFileStore(settings);
    }

    public void Dispose()
    {
        h.Dispose();
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task AGoodCloud_IsKeptWithItsScan_AndASecondTakesItsPlace_KeepingTheFirstBeside()
    {
        await SeedAsync();
        var first = PlyFile.Cloud(100);
        await StoreAsync(Output(first));

        var second = PlyFile.Cloud(250);
        var bytes = await StoreAsync(Output(second));

        var stored = new ScanStorage(files).FilePath(scanId, ScanStorage.PointCloudFile);
        Assert.Equal(second, await File.ReadAllBytesAsync(stored));
        Assert.Equal(second.Length, bytes);
        var kept = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(stored)!, "point-cloud-*.ply"));
        Assert.Matches(@"point-cloud-\d{8}T\d{6}Z\.ply$", kept);
        Assert.Equal(first, await File.ReadAllBytesAsync(kept));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(stored)!, "*.part"));
        await using var db = h.CreateContext();
        var scan = await db.WallScans.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((ScanStorage.PointCloudFile, (long?)second.Length), (scan.PointCloudPath, scan.PointCloudBytes));
    }

    [Fact]
    public async Task WithoutACloud_ThereIsNothingToKeep()
    {
        await SeedAsync();

        Assert.Null(await Service().CheckAsync(Output(null), wallId, CancellationToken.None));
    }

    [Theory]
    [InlineData("text PLY")]
    [InlineData("big-endian PLY")]
    [InlineData("no normals")]
    [InlineData("cut short")]
    [InlineData("a second element")]
    [InlineData("not a PLY file")]
    [InlineData("no poses.json")]
    [InlineData("a scan of another wall")]
    [InlineData("a scan not received")]
    [InlineData("a link")]
    [InlineData("a cloud folder that is a link")]
    [InlineData("a vertex count that overflows")]
    [InlineData("integer positions")]
    public async Task AnUnusableCloud_IsRefused_AndNothingIsKept(string broken)
    {
        await SeedAsync(received: broken != "a scan not received");
        var root = Broken(broken);

        var refusal = await Assert.ThrowsAsync<UserFacingException>(
            () => Service().CheckAsync(root, broken == "a scan of another wall" ? Guid.NewGuid() : wallId, CancellationToken.None));

        Assert.StartsWith("The scan's point cloud cannot be used", refusal.Message);
        if (broken.Contains("link", StringComparison.Ordinal))
        {
            Assert.Contains("is a link", refusal.Message);
        }

        Assert.False(File.Exists(new ScanStorage(files).FilePath(scanId, ScanStorage.PointCloudFile)));
    }

    [Fact]
    public async Task Retention_NeverTakesAScanThatHoldsItsCloud()
    {
        await SeedAsync(status: WallCaptureStatus.Draft);
        await StoreAsync(Output(PlyFile.Cloud(10)));
        var later = DateTimeOffset.UtcNow.AddYears(1);

        var outcome = await ScanUploadRetention.RunAsync(
            h.RootContextFactory, files, new WallCapturePipelineOptions(), later, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(0, outcome.Count);
        Assert.True(File.Exists(new ScanStorage(files).FilePath(scanId, ScanStorage.PointCloudFile)));
    }

    [Fact]
    public async Task ACrashedCopysLeftover_IsRemovedBeforeTheNextCopy_AndByRetention()
    {
        await SeedAsync();
        var derived = Path.GetDirectoryName(new ScanStorage(files).FilePath(scanId, ScanStorage.PointCloudFile))!;
        Directory.CreateDirectory(derived);
        await File.WriteAllBytesAsync(Path.Combine(derived, "point-cloud.ply.part"), [1, 2, 3]);

        await StoreAsync(Output(PlyFile.Cloud(10)));

        Assert.Empty(Directory.GetFiles(derived, "*.part"));
        await File.WriteAllBytesAsync(Path.Combine(derived, "point-cloud.ply.part"), [1, 2, 3]);
        File.SetLastWriteTimeUtc(Path.Combine(derived, "point-cloud.ply.part"), DateTime.UtcNow.AddDays(-30));
        await ScanUploadRetention.RunAsync(h.RootContextFactory, files, new WallCapturePipelineOptions(), DateTimeOffset.UtcNow, NullLogger.Instance, CancellationToken.None);
        Assert.Empty(Directory.GetFiles(derived, "*.part"));
        Assert.True(File.Exists(Path.Combine(derived, "point-cloud.ply")));
    }

    private ScanPointCloud Service() => new(h.DbContextFactory, files);

    private async Task<long> StoreAsync(string root)
    {
        var cloud = (await Service().CheckAsync(root, wallId, CancellationToken.None))!.Value;
        return await Service().StoreAsync(cloud, CancellationToken.None);
    }

    /// <summary>A pipeline output of the seeded scan, with <paramref name="cloud"/> as its cleaned cloud (none for null).</summary>
    private string Output(byte[]? cloud, bool poses = true)
    {
        var root = Path.Combine(dir, "out", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "cloud"));
        if (poses)
        {
            File.WriteAllText(Path.Combine(root, "poses.json"), $$"""{"schema": "blocwerk-poses/1", "scanId": "{{scanId}}", "frames": []}""");
        }

        if (cloud is not null)
        {
            File.WriteAllBytes(Path.Combine(root, ScanPointCloud.PipelineFile), cloud);
        }

        return root;
    }

    private string Broken(string broken)
    {
        var good = PlyFile.Cloud(20);
        var root = broken switch
        {
            "text PLY" => Output(PlyFile.Cloud(20, format: "ascii")),
            "big-endian PLY" => Output(PlyFile.Cloud(20, format: "binary_big_endian")),
            "no normals" => Output(PlyFile.Cloud(20, normals: false)),
            "cut short" => Output(good[..^5]),
            "a second element" => Output(PlyFile.Cloud(20, extra: "element face 3\nproperty list uchar int vertex_indices\n")),
            "not a PLY file" => Output([1, 2, 3, 4]),
            "no poses.json" => Output(good, poses: false),
            "a vertex count that overflows" => Output(PlyFile.Cloud(20, claimed: long.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            "integer positions" => Output(PlyFile.Cloud(20, xType: "int")),
            _ => Output(good),
        };
        if (broken == "a link")
        {
            var cloud = Path.Combine(root, ScanPointCloud.PipelineFile);
            File.Move(cloud, cloud + ".real");
            File.CreateSymbolicLink(cloud, cloud + ".real");
        }
        else if (broken == "a cloud folder that is a link")
        {
            Directory.Move(Path.Combine(root, "cloud"), Path.Combine(root, "elsewhere"));
            Directory.CreateSymbolicLink(Path.Combine(root, "cloud"), Path.Combine(root, "elsewhere"));
        }

        return root;
    }

    private async Task SeedAsync(bool received = true, WallCaptureStatus status = WallCaptureStatus.Succeeded)
    {
        await using var db = h.CreateContext();
        db.Users.Add(h.Owner);
        var wall = new Wall { Name = "Attic", OwnerId = h.Owner.Id };
        var capture = new WallCapture { WallId = wall.Id, CreatedByUserId = h.Owner.Id, Status = status };
        db.AddRange(wall, capture, new WallMember { WallId = wall.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
        db.WallScans.Add(new WallScan
        {
            CaptureId = capture.Id, SchemaVersion = "blocwerk-scan/1", ManifestJson = "{}", ReceivedAt = received ? DateTimeOffset.UtcNow : null,
        });
        await db.SaveChangesAsync();
        (wallId, scanId) = (wall.Id, capture.Id);
    }
}
