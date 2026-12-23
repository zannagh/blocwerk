// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>What the list says about each photo beside the photo itself: until when it was shown, who removed it, and the undo.</summary>
internal sealed class EarlierPhotoFacts
{
    private readonly WallPhotoRows rows;
    private readonly Dictionary<DateTimeOffset, string> removers;
    private readonly HashSet<string> undoNeeds = new(StringComparer.Ordinal);
    private readonly DateTimeOffset? undoUntil;

    private EarlierPhotoFacts(WallPhotoRows rows, Dictionary<DateTimeOffset, string> removers, (int From, DateTimeOffset Until)? undo)
    {
        (this.rows, this.removers) = (rows, removers);
        if (undo is not { } u)
        {
            return;
        }

        // The photos the undo puts back: per place, the newest one from before the update (as WallUndoPlanner picks them).
        var back = rows.Panels.Where(p => p.Generation <= u.From).GroupBy(p => (p.Col, p.Row))
            .Select(g => g.OrderByDescending(p => p.Generation).ThenBy(p => p.Id).First())
            .Where(p => !rows.LiveIds.Contains(p.Id)).ToList();
        if (back.TrueForAll(p => p.RemovedAt is null))
        {
            undoUntil = u.Until;
            undoNeeds.UnionWith(back.Select(p => p.Sha));
        }
    }

    public static async Task<EarlierPhotoFacts> LoadAsync(BlocwerkDbContext db, Guid wallId, WallPhotoRows rows, CancellationToken ct)
    {
        var removed = await db.WallRemovedPhotos.IgnoreQueryFilters().AsNoTracking().Where(p => p.WallId == wallId)
            .Join(db.Users.IgnoreQueryFilters(), p => p.RemovedByUserId, u => u.Id, (p, u) => new { p.RemovedAt, User = u }).ToListAsync(ct);
        var undo = await WallUndoGuard.FindAsync(db, wallId, ct);
        return new EarlierPhotoFacts(
            rows,
            removed.GroupBy(r => r.RemovedAt).ToDictionary(g => g.Key, g => g.First().User.Name),
            undo is null ? null : (undo.FromGeneration, undo.AppliedAt + WallUndoGuard.Limit));
    }

    public EarlierPhoto Complete(EarlierPhoto photo, DateTimeOffset until) => photo with
    {
        Until = until,
        RemovedBy = photo.RemovedAt is { } at ? removers.GetValueOrDefault(at) : null,
        EndsUndoOf = photo.RemovedAt is null && rows.SamePicture(photo.Sha!).Overlaps(undoNeeds) ? undoUntil : null,
    };

    /// <summary>The update that brought the next photo of its place; the reset it left behind has the exact time.</summary>
    public DateTimeOffset UntilOf(WallPhotoRows.PanelRow panel)
    {
        var next = rows.Panels.Where(p => (p.Col, p.Row) == (panel.Col, panel.Row) && p.Generation > panel.Generation)
            .OrderBy(p => p.Generation).ThenBy(p => p.At).FirstOrDefault();
        return next is null
            ? panel.At
            : rows.Resets.Where(r => r.Generation == next.Generation - 1).Select(r => (DateTimeOffset?)r.At).Max() ?? next.At;
    }
}
