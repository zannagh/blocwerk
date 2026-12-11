// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <inheritdoc />
internal sealed class DemoStatsService(RootDbContextFactory contexts) : IDemoStatsService
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, BouldersDocumentStats>> ForWallAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = contexts.CreateDbContext();
        if (!await Access.DemoWallGuard.IsDemoAsync(db, wallId, ct))
        {
            return new Dictionary<Guid, BouldersDocumentStats>();
        }

        var ids = await db.Boulders.AsNoTracking().Where(b => b.WallId == wallId).Select(b => b.Id).ToListAsync(ct);
        return await BoulderStatsCounts.LoadAsync(db, ids, ct);
    }

    /// <inheritdoc />
    public async Task<BouldersDocumentStats?> ForBoulderAsync(Guid boulderId, CancellationToken ct)
    {
        await using var db = contexts.CreateDbContext();
        var onDemo = await db.Boulders.AsNoTracking().AnyAsync(
            b => b.Id == boulderId && db.Walls.IgnoreQueryFilters().Any(w => w.Id == b.WallId && w.IsDemo), ct);
        return onDemo ? (await BoulderStatsCounts.LoadAsync(db, [boulderId], ct))[boulderId] : null;
    }
}
