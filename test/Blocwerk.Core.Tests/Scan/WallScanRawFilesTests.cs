// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The raw streams of a package: asked for, hash-checked, and needed before the commit.</summary>
public class WallScanRawFilesTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task RawFiles_AreMissingUntilSent_AndTheScanIsReceivedWithThem()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanRawPackage.Build(h.WallId);

        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        Assert.Contains(ScanRawPackage.Gyro, begun.Missing);
        Assert.Equal((files.Count, files.Values.Sum(f => (long)f.Length)), (begun.TotalFiles, begun.TotalBytes));
        foreach (var name in begun.Missing.Where(n => !n.StartsWith("raw/", StringComparison.Ordinal)))
        {
            await s.PutAsync(begun.ScanId, name, files[name]);
        }

        var early = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.CommitAsync(h.WallId, begun.ScanId, None));
        Assert.Equal([ScanRawPackage.Gyro, ScanRawPackage.Events], early.Problems);

        await s.PutMissingAsync(await s.Service.GetAsync(h.WallId, begun.ScanId, None), files);
        Assert.Equal(ScanUploadState.Received, (await s.Service.CommitAsync(h.WallId, begun.ScanId, None)).Status);
        Assert.Equal(files[ScanRawPackage.Gyro], await File.ReadAllBytesAsync(s.Storage.FilePath(begun.ScanId, ScanRawPackage.Gyro)));
    }

    [Fact]
    public async Task ARawFileWithTheWrongHash_IsRefused_AndLeavesNothing()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanRawPackage.Build(h.WallId);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        var changed = files[ScanRawPackage.Gyro].ToArray();
        changed[0] ^= 1;

        var wrong = await Assert.ThrowsAsync<ScanUploadException>(() => s.PutAsync(begun.ScanId, ScanRawPackage.Gyro, changed));

        Assert.Equal(ScanUploadException.Unprocessable, wrong.StatusCode);
        Assert.False(File.Exists(s.Storage.FilePath(begun.ScanId, ScanRawPackage.Gyro)));
        Assert.False(File.Exists(s.Storage.PartPath(begun.ScanId, ScanRawPackage.Gyro)));
        Assert.Contains(ScanRawPackage.Gyro, (await s.Service.GetAsync(h.WallId, begun.ScanId, None)).Missing);
    }

    [Fact]
    public async Task ARawFileNotListed_IsNotTaken()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var begun = await s.Service.BeginAsync(h.WallId, ScanRawPackage.Build(h.WallId).Manifest, None);

        var unknown = await Assert.ThrowsAsync<ScanUploadException>(() => s.PutAsync(begun.ScanId, "raw/other.csv", [1, 2]));

        Assert.Equal(ScanUploadException.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task ABeginAgain_WithOtherRawFilesBeforeAnythingArrived_Works()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, _) = ScanRawPackage.Build(h.WallId);
        await s.Service.BeginAsync(h.WallId, manifest, None);

        var again = await s.Service.BeginAsync(h.WallId, manifest with { RawFiles = null }, None);

        Assert.DoesNotContain(ScanRawPackage.Gyro, again.Missing);
    }

    [Theory]
    [InlineData("video/extra.mov", "is not a raw/* file name")]
    [InlineData("raw/../escape.csv", "is not a raw/* file name")]
    [InlineData("raw/sub/imu.csv", "is not a raw/* file name")]
    [InlineData("raw/imu.part", "is not a raw/* file name")]
    [InlineData("raw/imu.csv\n", "is not a raw/* file name")]
    public void ABadRawName_IsRefused(string name, string problem)
    {
        var wallId = Guid.NewGuid();
        var (manifest, _) = ScanPackageBuilder.Build(wallId);

        var problems = ScanManifestValidator.Validate(manifest with { RawFiles = [ScanRawPackage.Entry(name, [1])] }, wallId);

        Assert.Contains(problems, p => p.Contains(problem, StringComparison.Ordinal));
    }

    [Fact]
    public void ANullFileEntry_IsAProblem_NotACrash()
    {
        var wallId = Guid.NewGuid();
        var (manifest, _) = ScanRawPackage.Build(wallId);

        var problems = ScanManifestValidator.Validate(manifest with { Files = [.. manifest.Files!, null!], RawFiles = [null!] }, wallId);

        Assert.NotEmpty(problems);
    }

    [Fact]
    public void RawFiles_AreCheckedLikeFiles()
    {
        var wallId = Guid.NewGuid();
        var (manifest, _) = ScanRawPackage.Build(wallId);
        var gyro = manifest.RawFiles![0];
        var bad = manifest with { RawFiles = [gyro, gyro, gyro with { Name = "raw/b.csv", Sha256 = "nope" }] };

        var problems = ScanManifestValidator.Validate(bad, wallId);

        Assert.Contains(problems, p => p.Contains("rawFiles lists raw/imu-gyro.csv twice", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("raw/b.csv: sha256", StringComparison.Ordinal));
        var inFiles = ScanManifestValidator.Validate(manifest with { Files = [.. manifest.Files!, gyro] }, wallId);
        Assert.Contains(inFiles, p => p.Contains("belong in rawFiles", StringComparison.Ordinal));
        Assert.Empty(ScanManifestValidator.Validate(manifest, wallId));
    }
}
