// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.LookOver;

/// <summary>What the wall's admins are told about a 3D model that a clear scan made the wall's own without asking anybody.</summary>
/// <param name="AngleDeg">The main surface's angle the scan measured, which the wall took over.</param>
/// <param name="PlainSurfaces">Plain surfaces beside the wall that the scan left out of the model.</param>
/// <param name="PlainAreaM2">Their area in all, square metres.</param>
/// <param name="ClampedSurfaces">Other surfaces that lean outside the 0 to 90° a wall can have, and still have the nearest angle.</param>
/// <param name="CanStartAgain">Nobody has set a boulder yet, so an admin may still empty the wall and start again.</param>
public sealed record WallUncheckedModel(
    int AngleDeg,
    int PlainSurfaces,
    double PlainAreaM2,
    IReadOnlyList<ClampedSurface> ClampedSurfaces,
    bool CanStartAgain)
{
    /// <summary>Reads it from the stored model; <paramref name="angles"/> are the wall's segments' angles by the model's segment index.</summary>
    private static WallUncheckedModel From(string json, WallGeometryDocument document, IReadOnlyDictionary<int, int> angles, bool canStartAgain)
    {
        var plain = ScanModelClarity.LeftOut(JsonNode.Parse(json)!.AsObject())
            .Where(x => x.Reason == ScanModelClarity.Plain && x.AreaM2 >= ScanModelClarity.LeftOutM2).ToList();
        var clamped = document.Segments.Skip(1)
            .Select(s => (Segment: s, Measured: s.MeasuredAngleDeg ?? s.Facets.FirstOrDefault()?.MeasuredAngleDeg))
            .Where(x => x.Measured is < -0.5 or > 90.5)
            .Select(x => (x.Segment, Measured: (int)Math.Round(x.Measured!.Value), Set: x.Measured > 0 ? 90 : 0))
            .Where(x => angles.TryGetValue(x.Segment.Index, out var now) && now == x.Set)
            .Select(x => new ClampedSurface(x.Segment.Name ?? $"Surface {x.Segment.Index}", x.Measured, x.Set))
            .ToList();
        return new WallUncheckedModel(ScanModelEdits.SuggestedAngle(document), plain.Count, Math.Round(plain.Sum(x => x.AreaM2), 1), clamped, canStartAgain);
    }

    /// <summary>What to say about the wall's active model when nobody confirmed it; null for a confirmed, corrected or uploaded one.</summary>
    internal static async Task<WallUncheckedModel?> ReadAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var json = await db.WallGeometryModels.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.WallId == wallId && m.IsActive && m.Notes != null && m.Notes.Contains(ScanResultImporter.ByItselfNote))
            .Select(m => m.Json).FirstOrDefaultAsync(ct);
        if (json is null || WallGlyphService.ParseAndValidate(json).Document is not { } document)
        {
            return null;
        }

        var angles = await db.WallSegments.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.WallId == wallId && s.MarkerSegmentIndex != null)
            .Select(s => new { Index = s.MarkerSegmentIndex!.Value, s.Angle }).ToListAsync(ct);
        var used = await db.Boulders.IgnoreQueryFilters().AnyAsync(b => b.WallId == wallId, ct);
        return From(json, document, angles.GroupBy(a => a.Index).ToDictionary(g => g.Key, g => g.First().Angle), !used);
    }
}
