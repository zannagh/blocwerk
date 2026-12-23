// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Makes the 3D model of a scan its wall's active one, for a person's confirmation and for a clear model that goes on by
/// itself: the wall's angle, a segment per surface when it has none, then the swap, all in one transaction.
/// </summary>
internal static class ScanModelActivation
{
    /// <summary>
    /// Activates <paramref name="model"/> with the edited <paramref name="json"/>; a model the context does not know yet is
    /// added in the same step. What starting again needs (the angle from before, the segments made here) is written by
    /// <paramref name="record"/> before the swap, so a stop in between cannot lose it.
    /// </summary>
    public static async Task ActivateAsync(
        BlocwerkDbContext db,
        WallGeometryModel model,
        string json,
        WallGeometryDocument document,
        int? angleDeg,
        Action<int, int, IReadOnlyCollection<Guid>> record,
        CancellationToken ct)
    {
        // Not through the wall filter: the caller has checked who acts, and an administrator of the installation is no member.
        var wall = await db.Walls.IgnoreQueryFilters().FirstAsync(w => w.Id == model.WallId, ct);
        var before = wall.Angle;
        wall.Angle = angleDeg ?? ScanModelEdits.SuggestedAngle(document);
        List<WallSegment> made = await db.WallSegments.AnyAsync(s => s.WallId == wall.Id, ct) ? [] : ScanModelEdits.Segments(wall.Id, document, wall.Angle);
        db.WallSegments.AddRange(made);

        var (width, height) = ScanModelEdits.Size(document.Segments.SelectMany(s => s.Facets).Select(ScanModelEdits.Front));
        model.Json = json;
        (model.WidthMm, model.HeightMm) = (width > 0 ? width : null, height > 0 ? height : null);
        record(before, wall.Angle, made.Select(s => s.Id).ToList());

        // Callers check for another active model outside the swap's transaction: one a web upload activated since is refused here, not retired.
        var isNew = db.Entry(model).State == EntityState.Detached;
        await WallGlyphService.SwapActiveModelAsync(
            db,
            wall.Id,
            document,
            keep: model.Id,
            () =>
            {
                model.IsActive = true;
                if (isNew)
                {
                    db.WallGeometryModels.Add(model);
                }
            },
            refuseIfOtherActive: ScanResultImporter.GotAModelRefusal);
    }
}
