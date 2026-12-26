// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    /// <summary>
    /// Flags <paramref name="hold"/> and every overlap twin of it on a MORE peripheral panel as needing
    /// review, and returns the ids it flagged (the hold plus those twins) so the caller can scope the
    /// boulder fan-out to the same set. Reuses <see cref="GetPeripheralTwinIdsAsync"/> — the one traversal
    /// the unchanged-verdict path already uses — so both verdicts propagate over identical edges. No
    /// SaveChanges: the caller commits. A "changed" hold is physically a different hold, so every flagged
    /// copy also loses its glyph measurements and fingerprint (<see cref="Hold.InvalidateGlyphMeasurements"/>), unless
    /// it was marked before: what it has now was entered or measured after that.
    /// </summary>
    private async Task<HashSet<Guid>> FlagHoldAndPeripheralTwinsAsync(BlocwerkDbContext db, Hold hold)
    {
        // "Changed" says a hold is there (another one than before): the clicked hold is confirmed by that.
        hold.KeptUnconfirmedGeneration = null;
        MarkChanged(hold);

        var peripheralTwinIds = await GetPeripheralTwinIdsAsync(db, hold);
        var flagged = new HashSet<Guid>(peripheralTwinIds) { hold.Id };
        if (peripheralTwinIds.Count == 0)
        {
            return flagged;
        }

        var twins = await db.Holds
            .Where(h => peripheralTwinIds.Contains(h.Id))
            .ToListAsync();
        foreach (var twin in twins)
        {
            MarkChanged(twin);
        }

        return flagged;
    }

    private static void MarkChanged(Hold hold)
    {
        if (!hold.IsMarkedChanged)
        {
            hold.InvalidateGlyphMeasurements();
            hold.ForgetMountedHold();
        }

        hold.NeedsReview = true;
        hold.MarkedChanged = true;
    }

    /// <summary>
    /// Overlap twins of <paramref name="hold"/> (linked via <see cref="HoldLink"/>) that sit on a MORE
    /// peripheral panel — further from the (0,0) centre. The centre panel is ground truth, so a verdict
    /// recorded here — unchanged OR changed — carries to those twins (the same physical hold on an outer
    /// photo). Shared by both directions so neither can drift from the other.
    /// </summary>
    private async Task<List<Guid>> GetPeripheralTwinIdsAsync(BlocwerkDbContext db, Hold hold)
    {
        var twinIds = await db.HoldLinks
            .Where(l => l.HoldAId == hold.Id || l.HoldBId == hold.Id)
            .Select(l => l.HoldAId == hold.Id ? l.HoldBId : l.HoldAId)
            .ToListAsync();
        if (twinIds.Count == 0)
        {
            return [];
        }

        var selfCentrality = await PanelCentralityAsync(db, hold.WallPanelId);
        var twins = await db.Holds
            .Where(h => twinIds.Contains(h.Id))
            .Select(h => new { h.Id, h.WallPanelId })
            .ToListAsync();

        var peripheral = new List<Guid>();
        foreach (var twin in twins)
        {
            if (await PanelCentralityAsync(db, twin.WallPanelId) > selfCentrality)
            {
                peripheral.Add(twin.Id);
            }
        }

        return peripheral;
    }

    // A panel's distance from the (0,0) centre on the sparse panel grid (Manhattan). A null panel is a
    // legacy single-photo/centre hold, treated as the centre (0). Smaller = more central = more authoritative.
    private static async Task<int> PanelCentralityAsync(BlocwerkDbContext db, Guid? panelId)
    {
        if (panelId is not { } id)
        {
            return 0;
        }

        var pos = await db.WallPanels
            .Where(p => p.Id == id)
            .Select(p => new { p.Col, p.Row })
            .FirstOrDefaultAsync();
        return pos is null ? 0 : Math.Abs(pos.Col) + Math.Abs(pos.Row);
    }
}
