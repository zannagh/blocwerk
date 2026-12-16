// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>A view whose row cannot be stored leaves none of its files behind.</summary>
public class GpuRunnerPreviewStoreTests
{
    [Fact]
    public async Task APreviewWhoseRowCannotBeStored_DeletesTheViewFilesItSaved()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerCaptureFlow.StartAsync(h);
        Assert.Equal(RunnerJobOutcome.Ok, await f.PreviewAsync(7000));
        var root = Path.GetDirectoryName(f.Scenario.Files.ResolvePhysicalPath(f.Job.BundlePath))!;
        var before = ViewFiles(root);
        await using (var db = h.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER refuse_view BEFORE INSERT ON WallGeometrySplats BEGIN SELECT RAISE(ABORT, 'refused'); END");
        }

        await Assert.ThrowsAnyAsync<DbUpdateException>(f.InstallPreviewAsync);

        Assert.Equal(before, ViewFiles(root));
    }

    private static string[] ViewFiles(string root) =>
        [.. Directory.GetFiles(root, "*.spz", SearchOption.AllDirectories).Order()];
}
