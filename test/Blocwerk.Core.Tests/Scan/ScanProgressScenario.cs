// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A wall, new or with content, a scan in a state of its way, and the reader of the wall page's line.</summary>
internal sealed class ScanProgressScenario(WallTestHarness harness)
{
    public Guid ScanId { get; private set; }

    /// <summary>The jobs the reader finds; none unless a test sets them.</summary>
    public List<JobProgressItem> Jobs { get; } = [];

    /// <summary>The store the reader looks into; a store without a folder unless a test sets one.</summary>
    public ICaptureFileStore Files { get; set; } = NoFolder();

    public static async Task<ScanProgressScenario> SeedAsync(WallTestHarness h, WallCaptureStatus status, bool newWall = true, string? error = null)
    {
        await h.SeedWallAsync(holdCount: newWall ? 0 : 2);
        await using var db = h.CreateContext();
        var wall = await db.Walls.FirstAsync(w => w.Id == h.WallId);
        wall.Photo = newWall ? null : [1, 2, 3];
        await db.SaveChangesAsync();
        var s = new ScanProgressScenario(h);
        s.ScanId = await s.AddScanAsync(status, error);
        return s;
    }

    public async Task<Guid> AddScanAsync(WallCaptureStatus status, string? error = null, DateTimeOffset? at = null)
    {
        await using var db = harness.CreateContext();
        var scan = new WallCapture
        {
            WallId = harness.WallId, CreatedByUserId = harness.Owner.Id, GeometryMode = WallCaptureGeometryMode.Device, Status = status, Error = error,
            CreatedAt = at ?? DateTimeOffset.UtcNow,
        };
        db.WallCaptures.Add(scan);
        await db.SaveChangesAsync();
        if (at is not null)
        {
            // A save stamps the row with now.
            await db.WallCaptures.Where(c => c.Id == scan.Id).ExecuteUpdateAsync(x => x.SetProperty(c => c.UpdatedAt, at));
        }

        return scan.Id;
    }

    public async Task SetAsync(WallCaptureStatus status)
    {
        await using var db = harness.CreateContext();
        await db.WallCaptures.Where(c => c.Id == ScanId).ExecuteUpdateAsync(x => x.SetProperty(c => c.Status, status));
    }

    public async Task ActAsAsync(WallRole role) => harness.ActingUser = await harness.AddMemberAsync($"{role}@test", role);

    public ScanProgressService Service(IKioskContext? kiosk = null)
    {
        var reader = Substitute.For<IJobProgressReader>();
        reader.ReadAsync(Arg.Any<JobProgressScope>(), Arg.Any<CancellationToken>())
            .Returns(_ => new JobProgressSnapshot(DateTimeOffset.UtcNow, 0, Jobs));
        return new ScanProgressService(harness.DbContextFactory, harness.CurrentUser, reader, Files, kiosk);
    }

    public Task<ScanProgress?> ReadAsync(IKioskContext? kiosk = null) => Service(kiosk).GetAsync(harness.WallId, CancellationToken.None);

    private static ICaptureFileStore NoFolder()
    {
        var files = Substitute.For<ICaptureFileStore>();
        files.ResolvePhysicalPath(Arg.Any<string>()).Returns((string?)null);
        return files;
    }
}
