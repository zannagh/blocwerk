// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>The sweep after a wall is gone, and when the shapes' folder can't be read.</summary>
public sealed class HoldModelSweepTests
{
    [Fact]
    public async Task ADeletedWallsShape_GoesWithTheSweep()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        await using (var db = s.Wall.H.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == s.WallId).ExecuteDeleteAsync();
            Assert.Empty(await db.HoldProductModels.ToListAsync());
        }

        await HoldModelSweeps.RunAsync(s);

        Assert.Empty(s.StoredFiles());
    }

    [Fact]
    public async Task AnUnreadableShapesFolder_DoesNotStopTheOrphanSweep()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        var folder = Path.GetDirectoryName(s.Files.PathOf(s.StoredFiles()[0]))!;
        var captures = FileSystemCaptureFileStore.At(Directory.CreateTempSubdirectory("hold-orphans-").FullName);
        var orphan = await captures.SaveAsync([1, 2, 3], ".jpg", CancellationToken.None);
        File.SetLastWriteTimeUtc(captures.ResolvePhysicalPath(orphan)!, DateTime.UtcNow - TimeSpan.FromDays(3));
        File.SetUnixFileMode(folder, UnixFileMode.None);
        try
        {
            var result = await HoldModelSweeps.RunAsync(s, captures);

            Assert.Equal(1, result.OrphanFiles);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
