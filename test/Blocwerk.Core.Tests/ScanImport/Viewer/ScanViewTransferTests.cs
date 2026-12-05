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
    public async Task ANonAdmin_IsRefused()
    {
        using var s = await AppliedAsync();
        var service = Service(s, new User { Identifier = "member@test", DisplayName = "Member", Role = IdentityRole.User });

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportAsync(s.WallId, new MemoryStream(), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ImportAsync(new MemoryStream(), dryRun: true, default));
    }

    private static async Task<ScanViewerScenario> AppliedAsync()
    {
        var s = await ScanViewerScenario.CreateAsync();
        await s.StageAsync(PhotoA);
        await s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder));
        await s.ApplyAsync();
        return s;
    }

    private static async Task<byte[]> ExportAsync(ScanViewerScenario s)
    {
        using var zip = new MemoryStream();
        var package = await (await ServiceAsync(s)).ExportAsync(s.WallId, zip, default);
        Assert.Single(package.Zooms);
        Assert.NotNull(package.Mesh);
        return zip.ToArray();
    }

    /// <summary>The target as the journal replay leaves it: the same panels, no scan view rows or files.</summary>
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

    private static async Task AssertNothingAsync(ScanViewerScenario s)
    {
        await using var db = s.Harness.CreateContext();
        Assert.Empty(await db.WallScanZooms.ToListAsync());
        Assert.Empty(await db.WallScanMeshes.ToListAsync());
        Assert.Empty(await db.WallScanFiles.ToListAsync());
        Assert.Empty(s.StoredFiles());
    }

    private static async Task<ScanViewTransferService> ServiceAsync(ScanViewerScenario s)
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
