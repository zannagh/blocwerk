// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.ScanView.Transfer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// The scan view package: what a scan update stored for the viewer is exported, and imported where the journal replay
/// brought the same panels but no scan view; a dry run writes nothing, a second run adds nothing, anything that does not
/// fit refuses the whole import, and a failed write leaves neither a row nor a file.
/// </summary>
public class ScanViewTransferTests
{
    private static readonly byte[] PhotoA = [1, 2, 3];

    [Fact]
    public async Task AnExportedScanView_IsImportedWhereOnlyThePanelsAre_AndShowsTheSame()
    {
        using var s = await AppliedAsync();
        var before = (await s.ReadAsync())!;
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);

        var dry = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: true, default);

        Assert.Equal(["zoom", "mesh"], dry.Items.Select(i => i.Kind));
        Assert.All(dry.Items, i => Assert.Equal(ScanViewImportOutcome.Add, i.Outcome));
        Assert.Null(await s.ReadAsync());
        Assert.Empty(s.StoredFiles());

        var done = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.True(done.Applied);
        Assert.Equal(dry.FilesWritten, done.FilesWritten);
        var after = (await s.ReadAsync())!;
        Assert.Equal(before.Panels.Select(p => (p.PanelId, p.PhotoSha)), after.Panels.Select(p => (p.PanelId, p.PhotoSha)));
        Assert.Equal(before.Panels[0].Levels.SelectMany(l => l.Value.Values), after.Panels[0].Levels.SelectMany(l => l.Value.Values));
        Assert.Equal(before.Mesh!.Chunks.Select(c => c.Sha), after.Mesh!.Chunks.Select(c => c.Sha));
        Assert.NotNull(after.Panels[0].Camera);
        Assert.Equal(ViewerFolderBuilder.ChunkBytes(1), await s.ServeAsync(after.Mesh.Chunks[1].Sha));
    }

    [Fact]
    public async Task ASecondImport_AddsNothing()
    {
        using var s = await AppliedAsync();
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);
        await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);
        var files = s.StoredFiles();

        var again = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.False(again.Applied);
        Assert.Empty(again.FatalErrors);
        Assert.All(again.Items, i => Assert.Equal(ScanViewImportOutcome.AlreadyThere, i.Outcome));
        Assert.Equal(files.Order(), s.StoredFiles().Order());
    }

    [Fact]
    public async Task APanelShowingAnotherPhoto_RefusesTheWholeImport()
    {
        using var s = await AppliedAsync();
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);
        await using (var db = s.Harness.CreateContext())
        {
            foreach (var panel in await db.WallPanels.Where(p => p.WallId == s.WallId && p.Photo != null).ToListAsync())
            {
                // Another photo here (its hash is stamped from the bytes on save).
                panel.Photo = [9, 9, 9];
            }

            await db.SaveChangesAsync();
        }

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.False(report.Applied);
        Assert.Contains(report.Items, i => i is { Kind: "zoom", Outcome: ScanViewImportOutcome.Refused });
        Assert.Contains(report.Items, i => i is { Kind: "mesh", Outcome: ScanViewImportOutcome.Add });
        await AssertNothingAsync(s);
    }

    [Fact]
    public async Task AFailedWrite_LeavesNoRowAndNoFile()
    {
        using var s = await AppliedAsync();
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);
        var service = await ServiceAsync(s);
        service.BeforeCommit = () => throw new IOException("disk gone");

        var report = await service.ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.False(report.Applied);
        Assert.Contains("disk gone", Assert.Single(report.FatalErrors));
        await AssertNothingAsync(s);
    }

    [Fact]
    public async Task ACommitThatFails_IsReportedAsSuch_AndKeepsTheFiles()
    {
        using var s = await AppliedAsync();
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);
        var service = await ServiceAsync(s);
        service.DuringCommit = () => throw new LostConnectionException();

        var report = await service.ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.False(report.Applied);
        Assert.StartsWith("The commit failed", Assert.Single(report.FatalErrors));
        await using var db = s.Harness.CreateContext();
        Assert.Empty(await db.WallScanFiles.ToListAsync());
        Assert.NotEmpty(s.StoredFiles());
    }

    [Fact]
    public async Task AFileOverTheLimit_RefusesThePackage()
    {
        using var s = await AppliedAsync();
        var package = Rewrite(await ExportAsync(s), m => m with
        {
            Zooms = [m.Zooms[0] with { Files = [m.Zooms[0].Files[0] with { SizeBytes = ScanViewImportPlanner.MaxFileBytes + 1 }, .. m.Zooms[0].Files.Skip(1)] }],
        });

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: true, default);

        Assert.Contains("larger than a scan view can be", Assert.Single(report.Items).Detail);
    }

    [Fact]
    public async Task TooManyFiles_RefuseThePackage()
    {
        using var s = await AppliedAsync();
        var package = Rewrite(await ExportAsync(s), m =>
        {
            var model = m.Zooms[0].Files[0];
            var many = Enumerable.Range(0, ScanViewImportPlanner.MaxFiles + 1).Select(i => model with { Id = Guid.NewGuid(), Entry = $"files/{i}.webp" }).ToList();
            return m with { Zooms = [m.Zooms[0] with { Files = many }] };
        });

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: true, default);

        Assert.Contains("larger than a scan view can be", Assert.Single(report.Items).Detail);
    }

    [Fact]
    public async Task AnEntryOfAnotherLength_IsRefused()
    {
        using var s = await AppliedAsync();
        var package = Rewrite(await ExportAsync(s), m => m with
        {
            Zooms = [m.Zooms[0] with { Files = [m.Zooms[0].Files[0] with { SizeBytes = m.Zooms[0].Files[0].SizeBytes + 1 }, .. m.Zooms[0].Files.Skip(1)] }],
        });
        await ForgetScanViewAsync(s);

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.False(report.Applied);
        Assert.Contains(report.Items, i => i is { Kind: "zoom", Outcome: ScanViewImportOutcome.Refused } && i.Detail!.Contains("size differs"));
        await AssertNothingAsync(s);
    }

    [Fact]
    public async Task ANonAdmin_IsRefused()
    {
        using var s = await AppliedAsync();
        var service = Service(s, new User { Identifier = "member@test", DisplayName = "Member", Role = IdentityRole.User });

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportAsync(s.WallId, new MemoryStream(), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ImportAsync(new MemoryStream(), dryRun: true, default));
    }

    [Fact]
    public async Task ATargetWithALiveMesh_ShowsTheImportedOne_AndKeepsTheOtherAsAVersion()
    {
        using var s = await AppliedAsync();
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);
        var older = Guid.NewGuid();
        await using (var db = s.Harness.CreateContext())
        {
            db.WallScanMeshes.Add(new WallScanMesh { Id = older, GeometryModelId = s.Wall.ModelId, TextureWidth = 1, TextureHeight = 1, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.True(report.Applied);
        await using var check = s.Harness.CreateContext();
        var imported = report.Items.Single(i => i.Kind == "mesh").Id;
        Assert.Equal(imported, await Blocwerk.Core.Services.ScanView.ScanViewLiveMesh.IdAsync(check, s.WallId, default));
        Assert.True(await check.WallScanMeshes.AnyAsync(m => m.Id == older));
    }

    [Fact]
    public async Task AZoomForTheSamePhotoUnderAnotherId_IsReplacedByThePackages()
    {
        using var s = await AppliedAsync();
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);
        var (theirs, file) = await TargetZoomAsync(s);

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.True(report.Applied);
        Assert.Equal([theirs], report.ReplacedZoomIds);
        await using var db = s.Harness.CreateContext();
        var zoom = Assert.Single(await db.WallScanZooms.ToListAsync());
        Assert.Equal(report.Items.Single(i => i.Kind == "zoom").Id, zoom.Id);
        Assert.DoesNotContain(file, s.StoredFiles());
        Assert.Single((await s.ReadAsync())!.Panels);
    }

    [Fact]
    public async Task ADifferentRowUnderTheSameId_IsAConflict_NotASkip()
    {
        using var s = await AppliedAsync();
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);
        await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);
        await using (var db = s.Harness.CreateContext())
        {
            (await db.WallScanFiles.FirstAsync(f => f.ZoomId != null)).Sha256 = [1, 1, 1];
            await db.SaveChangesAsync();
        }

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.False(report.Applied);
        Assert.Contains(report.Items, i => i is { Kind: "zoom", Outcome: ScanViewImportOutcome.Refused } && i.Detail!.Contains("different zoom"));
    }

    [Fact]
    public async Task AnEntryUsedTwice_IsRefused()
    {
        using var s = await AppliedAsync();
        var package = Rewrite(await ExportAsync(s), m =>
        {
            var files = m.Zooms[0].Files;
            return m with { Zooms = [m.Zooms[0] with { Files = [files[0], files[1] with { Entry = files[0].Entry, SizeBytes = files[0].SizeBytes, Sha256 = files[0].Sha256 }] }] };
        });

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: true, default);

        Assert.Equal(ScanViewImportOutcome.Refused, Assert.Single(report.Items).Outcome);
    }

    [Fact]
    public void TheImportRoute_TakesAPackageOfAGigabyte()
    {
        // Kestrel's default body limit (about 30 MB) is below a scan view package (The Attic's is about 40 MB).
        var limit = typeof(Blocwerk.Web.Controllers.ScanViewAdminController).GetMethod(nameof(Blocwerk.Web.Controllers.ScanViewAdminController.Import))!
            .GetCustomAttributes(true).OfType<Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata>().Single();

        Assert.Equal(1024L * 1024 * 1024, limit.MaxRequestBodySize);
    }

    internal static async Task<ScanViewerScenario> AppliedAsync(PostgresTestDatabase? postgres = null)
    {
        var s = await ScanViewerScenario.CreateAsync(postgres);
        await s.StageAsync(PhotoA);
        await s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder));
        await s.ApplyAsync();
        return s;
    }

    internal static async Task<byte[]> ExportAsync(ScanViewerScenario s)
    {
        using var zip = new MemoryStream();
        var package = await (await ServiceAsync(s)).ExportAsync(s.WallId, zip, default);
        Assert.Single(package.Zooms);
        Assert.NotNull(package.Mesh);
        return zip.ToArray();
    }

    /// <summary>The target as the journal replay leaves it: the same panels, no scan view rows or files.</summary>
    internal static async Task ForgetScanViewAsync(ScanViewerScenario s)
    {
        await using (var db = s.Harness.CreateContext())
        {
            db.WallScanZooms.RemoveRange(await db.WallScanZooms.ToListAsync());
            db.WallScanMeshes.RemoveRange(await db.WallScanMeshes.ToListAsync());
            await db.SaveChangesAsync();
        }

        s.StoredFiles().ForEach(s.Store.Delete);
    }

    private static async Task AssertNothingAsync(ScanViewerScenario s)
    {
        await using var db = s.Harness.CreateContext();
        Assert.Empty(await db.WallScanZooms.ToListAsync());
        Assert.Empty(await db.WallScanMeshes.ToListAsync());
        Assert.Empty(await db.WallScanFiles.ToListAsync());
        Assert.Empty(s.StoredFiles());
    }

    /// <summary>A zoom the target made itself for the live photo, with one stored tile; returns it and the tile's stored name.</summary>
    private static async Task<(Guid Zoom, string File)> TargetZoomAsync(ScanViewerScenario s)
    {
        var stored = await s.Store.SaveAsync([5, 5, 5], ".webp", default);
        await using var db = s.Harness.CreateContext();
        var panel = (await db.WallPanels.Where(p => p.WallId == s.WallId && p.Photo != null).ToListAsync()).OrderByDescending(p => p.Generation).First();
        var zoom = new WallScanZoom { PanelId = panel.Id, PhotoSha256 = panel.PhotoSha256!, Width = 4, Height = 4, TileSize = 4, FadeFrom = 1, FadeTo = 2 };
        db.WallScanZooms.Add(zoom);
        db.WallScanFiles.Add(new WallScanFile
        {
            Kind = WallScanFileKind.Tile, ZoomId = zoom.Id, Level = 1, StoredPath = stored, ContentType = "image/webp", SizeBytes = 3, Sha256 = [5],
        });
        await db.SaveChangesAsync();
        return (zoom.Id, stored);
    }

    /// <summary>The package with its manifest changed by <paramref name="change"/>.</summary>
    private static byte[] Rewrite(byte[] package, Func<ScanViewPackage, ScanViewPackage> change)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry(ScanViewPackage.ManifestEntry)!;
            ScanViewPackage manifest;
            using (var read = entry.Open())
            {
                manifest = System.Text.Json.JsonSerializer.Deserialize<ScanViewPackage>(read, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
            }

            entry.Delete();
            using var write = zip.CreateEntry(ScanViewPackage.ManifestEntry).Open();
            System.Text.Json.JsonSerializer.Serialize(write, change(manifest), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        }

        return stream.ToArray();
    }

    internal static async Task<ScanViewTransferService> ServiceAsync(ScanViewerScenario s)
    {
        var admin = new User { Identifier = $"admin-{Guid.NewGuid():N}@test", DisplayName = "Admin", Role = IdentityRole.Admin };
        await using var db = s.Harness.CreateContext();
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        return Service(s, admin);
    }

    private static ScanViewTransferService Service(ScanViewerScenario s, User actingUser)
    {
        var currentUser = Substitute.For<ICurrentUserService>();
        currentUser.GetCurrentUserAsync().Returns(_ => Task.FromResult(actingUser));
        return new ScanViewTransferService(s.Harness.RootContextFactory, currentUser, s.Store, NullLogger<ScanViewTransferService>.Instance);
    }
}
