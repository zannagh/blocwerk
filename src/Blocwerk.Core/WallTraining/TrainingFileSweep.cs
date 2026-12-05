// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Removes what a crash or a failed delete left in the training folder: files no project names, and unfinished
/// writes. Only old ones, so an upload in progress is never touched.
/// </summary>
public sealed class TrainingFileSweep(RootDbContextFactory dbContextFactory, TrainingFileStore store, TimeProvider? time = null)
{
    public static readonly TimeSpan MinimumAge = TimeSpan.FromDays(1);

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>Returns how many files it removed.</summary>
    public async Task<int> SweepAsync(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow() - MinimumAge;
        var old = store.Files.ListFiles().Where(f => f.WrittenAt < cutoff).Select(f => f.Name).ToList();
        var removed = store.Files.PurgeTemp(MinimumAge);
        if (old.Count == 0)
        {
            return removed;
        }

        await using var db = dbContextFactory.CreateDbContext();
        var named = await db.TrainingProjects
            .Select(p => new { p.ImageFile, p.PreviewFile })
            .ToListAsync(ct);
        var bundles = await db.TrainingBundles.Where(b => b.File != string.Empty).Select(b => b.File).ToListAsync(ct);
        var keep = named.SelectMany(n => new[] { n.ImageFile, n.PreviewFile }).Concat(bundles).ToHashSet(StringComparer.Ordinal);
        var orphans = old.Where(name => !keep.Contains(name)).ToList();
        return removed + orphans.Count - store.TryDelete(orphans).Count;
    }
}
