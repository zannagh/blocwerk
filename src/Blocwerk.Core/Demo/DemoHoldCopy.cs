// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The live wall: one panel per cell (the newest, as the wall shows it) with its photo and that photo's hash, so the
/// photo is found under the demo wall by its sha; the holds those panels show at the current generation, with pull,
/// squeeze, stacking and product, but without their free-text names; and the links between them. Older generations,
/// staged photos and who made a link stay behind.
/// </summary>
internal static class DemoHoldCopy
{
    /// <summary>Adds the live panels, holds and links of <paramref name="source"/> to the demo wall.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="source">The wall copied from.</param>
    /// <param name="demoId">The demo wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The source hold id to demo hold id map.</returns>
    public static async Task<Dictionary<Guid, Guid>> AddAsync(BlocwerkDbContext db, Wall source, Guid demoId, CancellationToken ct)
    {
        var livePanels = await LiveWallHolds.LoadPanelIdsAsync(db, source.Id, ct);
        var panels = await AddPanelsAsync(db, livePanels, demoId, ct);
        var holds = await LiveWallHolds.Query(db, source.Id, source.CurrentGeneration, livePanels)
            .AsNoTracking()
            .ToListAsync(ct);
        var map = holds.ToDictionary(h => h.Id, _ => Guid.NewGuid());
        foreach (var hold in holds)
        {
            db.Holds.Add(Copy(hold, map, panels, demoId));
        }

        await AddLinksAsync(db, source.Id, map, demoId, ct);
        return map;
    }

    private static Hold Copy(Hold hold, Dictionary<Guid, Guid> holds, Dictionary<Guid, Guid> panels, Guid demoId)
    {
        var copy = hold.Clone();
        copy.Id = holds[hold.Id];
        copy.Revision = 0;
        copy.Name = null;
        copy.WallId = demoId;
        copy.WallPanelId = hold.WallPanelId is { } panel ? panels[panel] : null;
        copy.AlignmentSourceHoldId = null;
        copy.StackedOnHoldId = hold.StackedOnHoldId is { } under && holds.TryGetValue(under, out var to) ? to : null;
        return copy;
    }

    private static async Task<Dictionary<Guid, Guid>> AddPanelsAsync(
        BlocwerkDbContext db, List<Guid> live, Guid demoId, CancellationToken ct)
    {
        var map = new Dictionary<Guid, Guid>();
        foreach (var p in await db.WallPanels.AsNoTracking().Where(p => live.Contains(p.Id)).ToListAsync(ct))
        {
            var copy = new WallPanel
            {
                WallId = demoId,
                Col = p.Col,
                Row = p.Row,
                Photo = p.Photo,
                PhotoContentType = p.PhotoContentType,
                PhotoSha256 = p.PhotoSha256,
                Generation = p.Generation,
                PhotoRevision = p.PhotoRevision,
            };
            db.WallPanels.Add(copy);
            map[p.Id] = copy.Id;
        }

        return map;
    }

    private static async Task AddLinksAsync(
        BlocwerkDbContext db, Guid sourceId, Dictionary<Guid, Guid> holds, Guid demoId, CancellationToken ct)
    {
        var links = await db.HoldLinks.AsNoTracking().Where(l => l.WallId == sourceId).ToListAsync(ct);
        foreach (var link in links.Where(l => holds.ContainsKey(l.HoldAId) && holds.ContainsKey(l.HoldBId)))
        {
            db.HoldLinks.Add(new HoldLink
            {
                WallId = demoId,
                HoldAId = holds[link.HoldAId],
                HoldBId = holds[link.HoldBId],
                Kind = link.Kind,
                CreatedAt = link.CreatedAt,
            });
        }
    }
}
