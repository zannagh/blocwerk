// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldStacks;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallUndo;

/// <summary>Writes an undo plan: old photos and holds as a new version, boulders and links on them. The caller saves.</summary>
internal static class WallUndoWriter
{
    public static async Task WriteAsync(BlocwerkDbContext db, WallUndoPlan plan, Wall wall, Guid userId, CancellationToken ct)
    {
        var panels = await AddPanelsAsync(db, plan, ct);
        var copies = AddHolds(db, plan, panels, userId);
        await MoveBouldersAsync(db, plan, copies, ct);
        await MoveLinksAsync(db, plan, copies, userId, ct);
        await CloseFindingsAsync(db, plan, wall, ct);
        await MoveWallAsync(db, plan, wall, panels, userId, ct);
    }

    private static async Task<Dictionary<Guid, WallPanel>> AddPanelsAsync(BlocwerkDbContext db, WallUndoPlan plan, CancellationToken ct)
    {
        var added = new Dictionary<Guid, WallPanel>();
        var ids = plan.Cells.Select(c => c.OldId).ToList();
        foreach (var old in await db.WallPanels.Where(p => ids.Contains(p.Id)).ToListAsync(ct))
        {
            // The old date stays: the 3D view and the magnifier compare it with the date of the model's photos.
            var panel = new WallPanel
            {
                WallId = old.WallId,
                Col = old.Col,
                Row = old.Row,
                Photo = old.Photo,
                PhotoContentType = old.PhotoContentType,
                Generation = plan.NewGeneration,
                CreatedAt = old.CreatedAt,
            };
            db.WallPanels.Add(panel);
            db.CarryHashFrom(old, nameof(WallPanel.Photo), nameof(WallPanel.PhotoSha256), panel, nameof(WallPanel.PhotoSha256), panel.Photo);
            added[old.Id] = panel;
            await CopyPanelPartsAsync(db, old, panel, ct);
        }

        return added;
    }

    /// <summary>The panel's crop (so the crop can still be undone) and its marker observations.</summary>
    private static async Task CopyPanelPartsAsync(BlocwerkDbContext db, WallPanel old, WallPanel panel, CancellationToken ct)
    {
        if (await db.WallPanelCrops.AsNoTracking().FirstOrDefaultAsync(c => c.WallPanelId == old.Id, ct) is { } crop)
        {
            crop.WallPanelId = panel.Id;
            db.WallPanelCrops.Add(crop);
        }

        var markers = await db.WallMarkerObservations.AsNoTracking().Where(o => o.WallPanelId == old.Id && !o.FromStagedPhoto).ToListAsync(ct);
        foreach (var marker in markers)
        {
            (marker.Id, marker.WallPanelId, marker.PanelGeneration) = (Guid.NewGuid(), panel.Id, panel.Generation);
        }

        db.WallMarkerObservations.AddRange(markers);
    }

    private static Dictionary<Guid, Hold> AddHolds(BlocwerkDbContext db, WallUndoPlan plan, Dictionary<Guid, WallPanel> panels, Guid userId)
    {
        var centre = panels.Values.FirstOrDefault(p => p is { Col: 0, Row: 0 });
        var copies = new Dictionary<Guid, Hold>();
        foreach (var old in plan.OldHolds)
        {
            var copy = old.Clone();
            copy.Id = Guid.NewGuid();
            copy.WallPanelId = (old.WallPanelId is { } id ? panels[id] : centre)?.Id;
            copy.Generation = plan.NewGeneration;
            copy.AlignmentSourceHoldId = null;
            copy.KeptUnconfirmedGeneration = old.KeptUnconfirmedGeneration is null ? null : plan.NewGeneration;
            if (plan.Model.ShownModelId != plan.Record.ModelId)
            {
                ClearPlacement(copy);
            }

            copies[old.Id] = copy;
            db.Holds.Add(copy);
            db.HoldGenerationLinks.Add(new HoldGenerationLink
            {
                WallId = old.WallId,
                OldHoldId = old.Id,
                NewHoldId = copy.Id,
                Kind = HoldGenerationLinkKind.Same,
                FromGeneration = old.Generation,
                ToGeneration = plan.NewGeneration,
                CreatedByUserId = userId,
            });
        }

        HoldStacker.CarryForward(plan.OldHolds.Select(h => (h, copies[h.Id])).ToList());
        return copies;
    }

    /// <summary>The place was measured on another model: none is better than a wrong one.</summary>
    private static void ClearPlacement(Hold hold)
    {
        (hold.FacetId, hold.PlaneAMm, hold.PlaneBMm) = (null, null, null);
        (hold.FootprintMm, hold.ProtrusionMm, hold.VolumePlacementJson) = (null, null, null);
    }

    private static async Task MoveBouldersAsync(BlocwerkDbContext db, WallUndoPlan plan, Dictionary<Guid, Hold> copies, CancellationToken ct)
    {
        var ids = plan.Boulders.Select(b => b.State.Id).ToList();
        var parents = plan.Boulders.ToDictionary(b => b.State.Id, b => b.State.Parent);
        var boulders = await db.Boulders.Include(b => b.BoulderHolds).Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        foreach (var (state, kept, _) in plan.Boulders)
        {
            var boulder = boulders[state.Id];

            // An archived boulder moves along too: taken out of the archive later it must be on the current wall.
            var active = !state.Historic;
            (boulder.IsHistoric, boulder.IsArchived, boulder.NeedsReview, boulder.LostHold) = (state.Historic, state.Archived, state.Review, state.Lost);
            if (state.Parent is not { } parent || (parents.TryGetValue(parent, out var above) && above is null))
            {
                boulder.ParentBoulderId = state.Parent;
            }

            boulder.Generation = active ? plan.NewGeneration : state.Generation;
            if (!kept)
            {
                SetMarks(db, boulder, state.Marks.Select(m => active && copies.TryGetValue(m.Hold, out var copy) ? m with { Hold = copy.Id } : m));
            }
        }
    }

    /// <summary>The hold is part of the key, so a changed hold is a removed row and a new one.</summary>
    private static void SetMarks(BlocwerkDbContext db, Boulder boulder, IEnumerable<MarkState> marks)
    {
        var wanted = marks.ToDictionary(m => m.Hold);
        foreach (var row in boulder.BoulderHolds.ToList())
        {
            if (wanted.Remove(row.HoldId, out var mark))
            {
                (row.Type, row.Usage) = (mark.Type, mark.Usage);
            }
            else
            {
                db.BoulderHolds.Remove(row);
            }
        }

        db.BoulderHolds.AddRange(wanted.Values.Select(m => new BoulderHold
        {
            BoulderId = boulder.Id,
            HoldId = m.Hold,
            Type = m.Type,
            Usage = m.Usage,
        }));
    }

    private static async Task MoveLinksAsync(
        BlocwerkDbContext db, WallUndoPlan plan, Dictionary<Guid, Hold> copies, Guid userId, CancellationToken ct)
    {
        var rows = await db.HoldLinks.Where(l => l.WallId == plan.WallId).ToListAsync(ct);
        var gone = rows.Where(l => plan.Links.Remove.Contains(LinkState.KeyOf(l.HoldAId, l.HoldBId))).ToList();
        db.HoldLinks.RemoveRange(gone);
        foreach (var link in plan.Links.Add)
        {
            db.HoldLinks.Add(new HoldLink
            {
                WallId = plan.WallId,
                HoldAId = copies.TryGetValue(link.A, out var a) ? a.Id : link.A,
                HoldBId = copies.TryGetValue(link.B, out var b) ? b.Id : link.B,
                Kind = link.Kind,
                CreatedAt = link.At,
                CreatedByUserId = userId,
            });
        }
    }

    private static async Task CloseFindingsAsync(BlocwerkDbContext db, WallUndoPlan plan, Wall wall, CancellationToken ct)
    {
        var undone = plan.Cells.Select(c => c.UndoneId).ToList();
        var open = await db.WallLookOverFindings
            .Where(f => f.WallId == plan.WallId && f.Status == LookOverFindingStatus.Open).ToListAsync(ct);
        foreach (var finding in open.Where(f => f.PanelId is { } id && undone.Contains(id)))
        {
            finding.Status = LookOverFindingStatus.Superseded;
        }

        if (open.All(f => f.Status != LookOverFindingStatus.Open))
        {
            wall.LookOverPendingSince = null;
        }
    }

    private static async Task MoveWallAsync(
        BlocwerkDbContext db, WallUndoPlan plan, Wall wall, Dictionary<Guid, WallPanel> panels, Guid userId, CancellationToken ct)
    {
        var centreId = plan.Cells.FirstOrDefault(c => c.IsCentre)?.UndoneId;
        var undone = await db.WallPanels.FirstOrDefaultAsync(p => p.Id == centreId, ct);
        if (undone?.Photo is not null && !await db.WallResets.AnyAsync(r => r.WallId == wall.Id && r.Generation == plan.Record.ToGeneration, ct))
        {
            db.WallResets.Add(new WallReset
            {
                WallId = wall.Id,
                Generation = plan.Record.ToGeneration,
                PreviousPhoto = undone.Photo,
                PreviousPhotoContentType = undone.PhotoContentType,
                ResetByUserId = userId,
            });
        }

        if (panels.Values.FirstOrDefault(p => p is { Col: 0, Row: 0 }) is { } centre)
        {
            wall.Photo = centre.Photo;
            wall.PhotoContentType = centre.PhotoContentType;
        }

        wall.CurrentGeneration = plan.NewGeneration;
        wall.KeptHoldsGeneration = plan.NewGeneration;
        wall.LinksFinalizedGeneration = plan.Before.LinksFinalized ? plan.NewGeneration : null;
        wall.LastResetAt = DateTimeOffset.UtcNow;
    }
}
