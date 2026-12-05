// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The size limits: their defaults, the instance settings, and what a 30 minute scan needs.</summary>
public class ScanPackageLimitTests
{
    private const long Gib = 1024L * 1024 * 1024;

    [Fact]
    public void TheDefaults_LeaveRoomForThirtyMinutes()
    {
        var options = ScanUploadOptions.Bind(null);

        Assert.Equal((14 * Gib, 64L * 1024 * 1024, 45 * Gib), (options.MaxPackageBytes, options.MaxManifestBytes, options.MaxBytesPerUser));
        Assert.True(ScanPackageLimits.MaxFrames >= 30 * 60 * 60);
        Assert.True(ScanPackageLimits.MaxFiles >= (30 * 60 * 10 * 2) + 100);
    }

    [Fact]
    public void ThePackageAndManifestSizes_AreSettings()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:Scan:MaxPackageGb"] = "20", ["Blocwerk:Scan:MaxManifestMb"] = "100" })
            .Build();

        var options = ScanUploadOptions.Bind(configuration);

        Assert.Equal((20 * Gib, 100L * 1024 * 1024), (options.MaxPackageBytes, options.MaxManifestBytes));
    }

    [Theory]
    [InlineData(14, true)]
    [InlineData(15, false)]
    public void ThePackageSize_CountsFilesAndRawFiles(int videoGib, bool taken)
    {
        var wallId = Guid.NewGuid();
        var (manifest, _) = ScanRawPackage.Build(wallId);

        // Pieces of 512 MiB (the most one piece may be) less 50 kB, two per GiB, so the other files and the raw files fit
        // beside twenty-eight of them.
        var pieces = Enumerable.Range(0, videoGib * 2).Select(i => $"video/seg0-{i:D3}.mov").ToList();
        var segment = manifest.Segments![0] with { Videos = pieces.Select(p => new ScanVideoPiece(p, ScanPackageBuilder.Start)).ToList() };
        var big = manifest with
        {
            Segments = [segment],
            Files = [.. manifest.Files!.Where(f => !f.Name!.StartsWith("video/", StringComparison.Ordinal)),
                .. pieces.Select(p => new ScanFileEntry(p, ScanPackageLimits.MaxVideoFileBytes - 50_000, new string('a', 64)))],
        };

        var problems = ScanManifestValidator.Validate(big, wallId);

        Assert.Equal(taken, problems.Count == 0);
        if (!taken)
        {
            Assert.Contains("at most 14336 MB", Assert.Single(problems), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheConfiguredPackageSize_BoundsABegin_RawFilesIncluded()
    {
        using var h = new WallTestHarness();
        var (manifest, files) = ScanRawPackage.Build(h.WallId);
        var total = files.Values.Sum(f => (long)f.Length);
        using var s = new ScanScenario(h, options: new ScanUploadOptions { MaxPackageBytes = total - 1 });
        await s.SeedScanWallAsync();
        manifest = manifest with { WallId = h.WallId };

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.BeginAsync(h.WallId, manifest, CancellationToken.None));

        Assert.Equal(ScanUploadException.BadRequest, refused.StatusCode);
    }
}
