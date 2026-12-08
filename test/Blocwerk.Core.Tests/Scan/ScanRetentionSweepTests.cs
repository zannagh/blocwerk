// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Retention;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>Scan retention failing as a whole does not stop the capture sweep.</summary>
public class ScanRetentionSweepTests
{
    [Fact]
    public async Task WhenScanRetentionFails_TheRestOfTheSweepStillRuns()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);

        // A context without a database: the retention's first read throws.
        var broken = new ScanRetention(
            new RootDbContextFactory(new DbContextOptions<BlocwerkDbContext>()), s.Files, new ScanRetentionOptions(),
            NullLogger<ScanRetention>.Instance);
        var options = new WallCapturePipelineOptions();
        var orphan = await s.Files.SaveAsync([1, 2, 3], ".jpg", CancellationToken.None);
        File.SetLastWriteTimeUtc(s.Files.ResolvePhysicalPath(orphan)!, DateTime.UtcNow - options.OrphanGrace - TimeSpan.FromHours(1));

        // The orphan sweep comes after the scan retention.
        var result = await new WallCaptureSweeper(h.RootContextFactory, s.Files, options, NullLogger<WallCaptureSweeper>.Instance, broken)
            .SweepAsync(CancellationToken.None);

        Assert.Equal(1, result.OrphanFiles);
        Assert.False(File.Exists(s.Files.ResolvePhysicalPath(orphan)!));
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => broken.RunAsync(CancellationToken.None));
    }
}
