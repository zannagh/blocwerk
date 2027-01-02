// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>
/// Builds the documents of the <see cref="DocumentAudience.Public"/> class, on a public-only context and nothing else: the
/// context's own filters decide what exists (a public wall, its live panels and holds, its published unarchived boulders),
/// so no query here lifts a filter, and no query selects a person's column (no creator, setter, maintainer or user id). The
/// byline is handed in (<see cref="PublicSetterCredits"/>): the setters who agreed by name, otherwise
/// <see cref="DocumentAudiences.PublicByline"/>. Hold products are left out: the catalogue is closed to a
/// public-only context. A wall that is private or missing builds nothing.
/// </summary>
internal static class PublicDocumentBuilder
{
    private const string Jpeg = "image/jpeg";

    /// <summary>
    /// The wall document without the maintainer, or null when the wall is not public. A segment's measured angle is a fact
    /// about the wall, not about a person, so the public gets it as everyone else does.
    /// </summary>
    public static async Task<WallDocument?> WallAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        EnsurePublicOnly(db);
        var wall = await db.Walls.AsNoTracking()
            .Where(w => w.Id == wallId)
            .Select(w => new
            {
                w.Name, w.Description, w.Angle, w.CurrentGeneration, w.BorderPoints,
                w.UnderMaintenance,
                w.AllowInBetweenGrades,
            })
            .FirstOrDefaultAsync(ct);
        if (wall is null)
        {
            return null;
        }

        var segments = await db.WallSegments.AsNoTracking().Where(s => s.WallId == wallId).ToListAsync(ct);
        var live = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var panels = await db.WallPanels.AsNoTracking()
            .Where(p => live.Contains(p.Id))
            .Select(p => new { p.Id, p.Col, p.Row, p.Generation, p.PhotoSha256, p.PhotoContentType })
            .ToListAsync(ct);
        var covers = await CoverPhotoShas.ReadAsync(db, db.Walls, [wallId], ct);
        return new WallDocument(
            DataDocumentSchema.Version,
            wallId,
            wall.Name,
            wall.Description,
            wall.Angle,
            wall.CurrentGeneration,
            covers.GetValueOrDefault(wallId),
            DocumentPoints.From(wall.BorderPoints),
            segments.OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
                .Select(s => new WallDocumentSegment(
                    s.Id,
                    s.Name,
                    s.Kind.ToString(),
                    s.Angle,
                    s.Yaw,
                    s.SortOrder,
                    DocumentPoints.From(s.Points)!,
                    WallMeasuredAngle.Stored(s.MeasuredAngle)))
                .ToList(),
            panels.OrderBy(p => p.Row).ThenBy(p => p.Col).ThenBy(p => p.Id)
                .Select(p => new WallDocumentPanel(p.Id, p.Col, p.Row, p.Generation, ContentHash.ToHex(p.PhotoSha256), p.PhotoContentType ?? Jpeg))
                .ToList(),
            wall.UnderMaintenance,
            InBetweenGrades: wall.AllowInBetweenGrades);
    }

    /// <summary>The holds document without products, or null when the wall is not public.</summary>
    public static async Task<HoldsDocument?> HoldsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        EnsurePublicOnly(db);
        var generation = await db.Walls.AsNoTracking()
            .Where(w => w.Id == wallId)
            .Select(w => (int?)w.CurrentGeneration)
            .FirstOrDefaultAsync(ct);
        if (generation is null)
        {
            return null;
        }

        var panels = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var holds = await LiveWallHolds.Query(db, wallId, generation.Value, panels).AsNoTracking()
            .Select(h => new
            {
                h.Id, h.WallPanelId, h.Generation, h.X, h.Y, h.Radius, h.Color, h.Category, h.HandType, h.IsOnKickboard,
                h.IsVirtual, Kept = h.KeptUnconfirmedGeneration != null, h.StackedOnHoldId, h.ShapePoints,
                h.ShapeControlPoints, h.ShapeHoles, h.PullDx, h.PullDy, h.SqueezeDx, h.SqueezeDy,
                h.TurnDeg, h.TurnFrameId, h.UseWallArrow, h.ForHand,
            })
            .ToListAsync(ct);
        var documented = holds.OrderBy(h => h.Id).Select(h => HoldsDocumentGrip.With(new HoldsDocumentHold(
            h.Id, h.WallPanelId, h.Generation, h.X, h.Y, h.Radius, h.Color, h.Category.ToString(), h.HandType?.ToString(),
            h.IsOnKickboard, h.IsVirtual, h.Kept, h.StackedOnHoldId, DocumentPoints.From(h.ShapePoints),
            DocumentPoints.From(h.ShapeControlPoints), DocumentPoints.Rings(h.ShapeHoles)),
            new StoredDirections(
                h.PullDx, h.PullDy, h.SqueezeDx, h.SqueezeDy, h.TurnDeg, h.TurnFrameId, h.UseWallArrow, h.ForHand, h.Radius))).ToList();
        return new HoldsDocument(DataDocumentSchema.Version, wallId, generation.Value, documented);
    }

    /// <summary>
    /// The published, unarchived boulders with no person in them and no report open about them, or null when the wall is
    /// not public. They carry the day they were made, not the time (<see cref="PublicDays"/>).
    /// </summary>
    public static async Task<BouldersDocument?> BouldersAsync(
        BlocwerkDbContext db, Guid wallId, PublicSetterCredits credits, CancellationToken ct)
    {
        EnsurePublicOnly(db);
        if (!await db.Walls.AnyAsync(w => w.Id == wallId, ct))
        {
            return null;
        }

        // The context's filter leaves drafts and archived boulders out; the predicate says so again for the reader.
        var boulders = await db.Boulders.AsNoTracking()
            .Where(b => b.WallId == wallId && !b.IsDraft && !b.IsArchived)
            .Select(b => new PublicBoulderRow(
                b.Id, b.Name, b.Grade, b.Generation, b.IsHistoric, b.CreatedAt, b.PublishedAt, b.NoMatch, b.KickboardFootholdsOn,
                b.HandsFollowFeet, b.FootColorOnly, b.CustomRule, b.Styles, b.ParentBoulderId, b.HoldTypes, b.LapGrades))
            .ToListAsync(ct);
        boulders.RemoveAll(b => credits.Reported.Contains(b.Id));
        var days = PublicDays.Of(boulders.Select(b => (b.Id, b.CreatedAt)));
        var ids = boulders.Select(b => b.Id).ToHashSet();
        var holds = (await db.BoulderHolds.AsNoTracking()
                .Where(h => ids.Contains(h.BoulderId))
                .Select(h => new { h.BoulderId, h.HoldId, h.Type, h.Usage })
                .ToListAsync(ct))
            .ToLookup(h => h.BoulderId, h => new BouldersDocumentHold(h.HoldId, h.Type.ToString(), h.Usage.ToString()));
        var styles = await WallStyleQueries.CatalogAsync(db, wallId, ct);
        var holdTypes = await WallHoldTypeQueries.CatalogAsync(db, wallId, ct);
        var documented = boulders.OrderBy(b => b.Id).Select(b => Map(b, days[b.Id], credits.Of(b.Id), ids, holds[b.Id], styles, holdTypes)).ToList();
        var ownStyles = styles.Own.Select(s => new BouldersDocumentStyle(s.Name, (int)s.Flag, s.Hidden)).ToList();
        var ownHoldTypes = holdTypes.Own.Select(t => new BouldersDocumentHoldType(t.Name, (int)t.Flag, t.Hidden)).ToList();
        return new BouldersDocument(
            DataDocumentSchema.Version,
            wallId,
            documented,
            ownStyles.Count > 0 ? ownStyles : null,
            ownHoldTypes.Count > 0 ? ownHoldTypes : null);
    }

    // A parent the visitor cannot see (a draft, an archived boulder) is not named: its id would tell that it exists.
    private static BouldersDocumentBoulder Map(
        PublicBoulderRow b, DateTimeOffset created, string byline, HashSet<Guid> visible, IEnumerable<BouldersDocumentHold> holds, BoulderStyleCatalog styles,
        BoulderHoldTypeCatalog holdTypes) => new(
        b.Id,
        b.Name,
        b.Grade,
        b.Generation,
        Draft: null,
        b.IsHistoric,
        IsArchived: false,
        created,
        b.PublishedAt is { } published ? PublicDays.Of(published) : null,
        byline,
        b.NoMatch,
        b.KickboardFootholdsOn,
        b.HandsFollowFeet,
        b.FootColorOnly,
        BoulderStatsCounts.None,
        holds.OrderBy(h => h.HoldId).ToList(),
        b.CustomRule,
        styles.ToNames(b.Styles),
        b.ParentBoulderId is { } parent && visible.Contains(parent) ? parent : null,
        BoulderHoldTypes.FirstGrip(b.HoldTypes) is var grip && grip != BoulderHoldType.None ? BoulderHoldTypes.Label(grip) : null,
        holdTypes.ToNames(b.HoldTypes) is { Count: > 0 } names ? names : null,
        LapGrades: b.LapGrades);

    private static void EnsurePublicOnly(BlocwerkDbContext db)
    {
        if (!db.PublicOnly)
        {
            throw new InvalidOperationException("A public document is built on a public-only context.");
        }
    }
}
