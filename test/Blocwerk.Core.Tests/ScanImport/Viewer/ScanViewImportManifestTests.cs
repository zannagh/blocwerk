// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.ScanView.Transfer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// An imported scan mesh becomes the wall's live mesh at once, so the import writes <c>wall.manifest</c>: a cached
/// manifest that still lists the previous mesh (whose files are no longer served) is rebuilt instead of aging out.
/// </summary>
public class ScanViewImportManifestTests
{
    private static readonly byte[] PhotoA = [1, 2, 3];

    [Fact]
    public async Task ImportingAMesh_WritesAManifestRow_ForTheWall()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        await s.StageAsync(PhotoA);
        await s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder));
        await s.ApplyAsync();
        var service = await ServiceAsync(s);
        using var zip = new MemoryStream();
        await service.ExportAsync(s.WallId, zip, default);
        await ForgetScanViewAsync(s);
        var before = await ManifestRowsAsync(s);

        var report = await service.ImportAsync(new MemoryStream(zip.ToArray()), dryRun: false, default);

        Assert.True(report.Applied);
        Assert.Equal(before + 1, await ManifestRowsAsync(s));
    }

    private static async Task<int> ManifestRowsAsync(ScanViewerScenario s)
    {
        await using var db = s.Harness.CreateContext();
        return await db.WallChanges.CountAsync(c => c.WallId == s.WallId && c.Kind == FeedKinds.WallManifest);
    }

    /// <summary>The target without its scan view rows and files, as in <see cref="ScanViewTransferTests"/>.</summary>
    private static async Task ForgetScanViewAsync(ScanViewerScenario s)
    {
        await using (var db = s.Harness.CreateContext())
        {
            db.WallScanZooms.RemoveRange(await db.WallScanZooms.ToListAsync());
            db.WallScanMeshes.RemoveRange(await db.WallScanMeshes.ToListAsync());
            await db.SaveChangesAsync();
        }

        s.StoredFiles().ForEach(s.Store.Delete);
    }

    private static async Task<ScanViewTransferService> ServiceAsync(ScanViewerScenario s)
    {
        var admin = new User { Identifier = $"admin-{Guid.NewGuid():N}@test", DisplayName = "Admin", Role = IdentityRole.Admin };
        await using (var db = s.Harness.CreateContext())
        {
            db.Users.Add(admin);
            await db.SaveChangesAsync();
        }

        var currentUser = Substitute.For<ICurrentUserService>();
        currentUser.GetCurrentUserAsync().Returns(_ => Task.FromResult(admin));
        return new ScanViewTransferService(s.Harness.RootContextFactory, currentUser, s.Store, NullLogger<ScanViewTransferService>.Instance);
    }
}
