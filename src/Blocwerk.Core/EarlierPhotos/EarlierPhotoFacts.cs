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

    private EarlierPhotoFacts(WallPhotoRows rows, Dictionary<DateTimeOffset, string> removers, (int From, IReadOnlyList<Guid> Panels, DateTimeOffset Until)? undo)
    {
        (this.rows, this.removers) = (rows, removers);
        if (undo is not { } u)
        {
            return;
        }

        // The photos the undo puts back, as WallUndoPlanner picks them: for each panel of the update that is still shown, the
        // newest one from before it. Without one, or once one is removed, the planner refuses, so there is nothing to lose.
        var back = rows.Panels.Where(p => rows.LiveIds.Contains(p.Id) && u.Panels.Contains(p.Id))
            .Select(live => rows.Panels.Where(p => (p.Col, p.Row) == (live.Col, live.Row) && p.Generation <= u.From)
                .OrderByDescending(p => p.Generation).ThenBy(p => p.Id).FirstOrDefault())
            .ToList();
        if (back.TrueForAll(p => p is { RemovedAt: null }))
        {
            undoUntil = u.Until;
            undoNeeds.UnionWith(back.Select(p => p!.Sha));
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
            undo is null ? null : (undo.FromGeneration, WallState.FromJson(undo.AfterJson!).Panels, undo.AppliedAt + WallUndoGuard.Limit));
    }

    public EarlierPhoto Complete(EarlierPhoto photo, int replacedBy) => photo with
    {
        ReplacedBy = replacedBy,
        Until = UntilOf(replacedBy) ?? photo.At,
        RemovedBy = photo.RemovedAt is { } at ? removers.GetValueOrDefault(at) : null,
        EndsUndoOf = photo.RemovedAt is null && rows.SamePicture(photo.Sha!).Overlaps(undoNeeds) ? undoUntil : null,
    };

    /// <summary>The version that brought the next photo of its place.</summary>
    public int ReplacedBy(WallPhotoRows.PanelRow panel) =>
        rows.Panels.Where(p => (p.Col, p.Row) == (panel.Col, panel.Row) && p.Generation > panel.Generation)
            .Select(p => (int?)p.Generation).Min() ?? panel.Generation;

    /// <summary>When a version came: the reset it left behind has the exact time, else its own photos say about when.</summary>
    private DateTimeOffset? UntilOf(int version) =>
        rows.Resets.Where(r => r.Generation == version - 1).Select(r => (DateTimeOffset?)r.At).Max()
        ?? rows.Panels.Where(p => p.Generation == version).Select(p => (DateTimeOffset?)p.At).Max();
}
