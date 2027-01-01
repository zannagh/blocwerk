// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>The shapes on disk, under <c>hold-models/</c> of the wall-image storage root, each row its own file.</summary>
public sealed class HoldModelFiles(BlocwerkSettings settings)
{
    private readonly FileSystemCaptureFileStore store =
        FileSystemCaptureFileStore.At(Path.Combine(settings.WallImage.StoragePath, "hold-models"));

    internal HoldModelSettings Limits => settings.HoldModels;

    internal HoldModelUploadLimit Uploads { get; } = new();

    /// <summary>What is free on the volume the shapes are on.</summary>
    internal long FreeBytes() => new ScanStorage(FileSystemCaptureFileStore.At(settings.WallImage.StoragePath)).FreeBytes();

    public Task<string> SaveAsync(byte[] glb) => store.SaveAsync(glb, ".glb", CancellationToken.None);

    /// <summary>The file's path, or null when it is not there.</summary>
    public string? PathOf(string name) => store.ResolvePhysicalPath(name) is { } path && File.Exists(path) ? path : null;

    public void Delete(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            store.Delete(name);
        }
    }

    /// <summary>
    /// Removes files no row names, once older than <paramref name="grace"/> (a row may not be written yet): what a
    /// deleted wall, gym or account leaves, as its rows go in the database.
    /// </summary>
    public async Task<int> SweepAsync(BlocwerkDbContext db, TimeSpan grace, CancellationToken ct = default)
    {
        var named = (await db.HoldProductModels.IgnoreQueryFilters().Select(m => m.FileName).ToListAsync(ct)).ToHashSet();
        var cutoff = DateTimeOffset.UtcNow - grace;
        var orphans = store.ListFiles().Where(f => f.WrittenAt <= cutoff && !named.Contains(f.Name)).Select(f => f.Name).ToList();
        Delete(orphans);
        store.PurgeTemp(grace);
        return orphans.Count;
    }
}
