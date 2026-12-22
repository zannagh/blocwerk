// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>A view whose row cannot be stored leaves none of its files behind; one whose commit failed keeps them.</summary>
public class GpuRunnerPreviewStoreTests
{
    [Fact]
    public async Task APreviewWhoseRowCannotBeStored_DeletesTheViewFilesItSaved_AndKeepsTheInstalledView()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerCaptureFlow.StartAsync(h);
        var (root, before) = await InstallFirstViewAsync(f);
        await using (var db = h.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER refuse_view BEFORE INSERT ON WallGeometrySplats BEGIN SELECT RAISE(ABORT, 'refused'); END");
        }

        Assert.Equal(RunnerJobOutcome.Ok, await f.PreviewAsync(10000));
        await Assert.ThrowsAnyAsync<DbUpdateException>(f.InstallPreviewAsync);

        Assert.NotEmpty(before);
        Assert.Equal(before, ViewFiles(root));
    }

    [Fact]
    public async Task APreviewWhoseRowCannotBeStored_IsNotMarkedInstalled_AndInstallsOnceTheStoreWorksAgain()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerCaptureFlow.StartAsync(h);
        await InstallFirstViewAsync(f);
        var first = (await f.Runners.FindAsync(f.Job.Id, CancellationToken.None))!;
        await using (var db = h.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER refuse_view BEFORE INSERT ON WallGeometrySplats BEGIN SELECT RAISE(ABORT, 'refused'); END");
        }

        Assert.Equal(RunnerJobOutcome.Ok, await f.PreviewAsync(10000));
        await Assert.ThrowsAnyAsync<DbUpdateException>(f.InstallPreviewAsync);

        // The model still shows the preview of step 7000, and the job says so; the one of step 10000 waits again.
        var refused = (await f.Runners.FindAsync(f.Job.Id, CancellationToken.None))!;
        Assert.Equal((7000, first.InstalledPreviewPath), (refused.PreviewInstalledStep, refused.InstalledPreviewPath));
        Assert.Equal(10000, refused.PreviewStep);
        Assert.NotNull(refused.PreviewPath);
        Assert.True(File.Exists(f.Scenario.Files.ResolvePhysicalPath(first.InstalledPreviewPath!)), "the installed preview's file is kept");
        Assert.Contains(f.Job.Id, await f.Runners.PendingPreviewsAsync(CancellationToken.None));

        await using (var db = h.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER refuse_view");
        }

        await f.InstallPreviewAsync();
        var installed = (await f.Runners.FindAsync(f.Job.Id, CancellationToken.None))!;
        Assert.Equal((10000, refused.PreviewPath, (string?)null), (installed.PreviewInstalledStep, installed.InstalledPreviewPath, installed.PreviewPath));
        Assert.False(File.Exists(f.Scenario.Files.ResolvePhysicalPath(first.InstalledPreviewPath!)), "the older preview's file goes once the newer is the view");
    }

    [Fact]
    public async Task APreviewWhoseCommitFails_KeepsTheViewFilesItSaved()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerCaptureFlow.StartAsync(h);
        var (root, before) = await InstallFirstViewAsync(f);
        Assert.Equal(RunnerJobOutcome.Ok, await f.PreviewAsync(10000));
        ((TestRootDbContextFactory)h.RootContextFactory).Interceptors = [new RefuseCommitInterceptor()];

        await Assert.ThrowsAsync<InvalidOperationException>(f.InstallPreviewAsync);

        // Not an IOException: the install turns those into a dropped preview. The commit may have gone through: a row can name the new files, so they stay.
        Assert.True(ViewFiles(root).Length > before.Length);
        Assert.Subset(ViewFiles(root).ToHashSet(), before.ToHashSet());
    }

    private static async Task<(string Root, string[] Files)> InstallFirstViewAsync(RunnerCaptureFlow f)
    {
        Assert.Equal(RunnerJobOutcome.Ok, await f.PreviewAsync(7000));
        await f.InstallPreviewAsync();
        var root = Path.GetDirectoryName(f.Scenario.Files.ResolvePhysicalPath(f.Job.BundlePath))!;
        return (root, ViewFiles(root));
    }

    private static string[] ViewFiles(string root) =>
        [.. Directory.GetFiles(root, "*.spz", SearchOption.AllDirectories).Order()];
}
