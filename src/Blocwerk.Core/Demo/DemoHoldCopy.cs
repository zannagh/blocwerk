// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The live wall: one panel per cell (the newest, as the wall shows it) with its photo, cleaned of metadata
/// (<see cref="DemoPhotos"/>) and found under the demo wall by the clean photo's hash; the holds those panels show at
/// the current generation, with shape, colour, pull, squeeze, stacking, product and measured geometry; and the links
/// between them, dated to the day (<see cref="DemoDates"/>). Only the hold columns named in <see cref="Copy"/> go over,
/// so a new column stays behind until it is added there: free-text names, review and look-over state, detection
/// proposals and fingerprints never do. Older generations, staged photos and who made a link stay behind.
/// </summary>
internal static class DemoHoldCopy
{
    /// <summary>Adds the live panels, holds and links of <paramref name="source"/> to the demo wall.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="source">The wall copied from.</param>
    /// <param name="demoId">The demo wall.</param>
    /// <param name="dates">The copy's times.</param>
    /// <param name="lookOver">The app admin's choices for the panels' photos.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The source to demo maps of the copied holds and panels, and whether a panel photo was withheld.</returns>
    public static async Task<DemoLiveWall> AddAsync(
        BlocwerkDbContext db, Wall source, Guid demoId, DemoDates dates, DemoLookOver lookOver, CancellationToken ct)
    {
        var livePanels = await LiveWallHolds.LoadPanelIdsAsync(db, source.Id, ct);
        var (panels, withheld) = await AddPanelsAsync(db, source.Id, livePanels, demoId, lookOver, ct);
        var panelIds = panels.ToDictionary(p => p.Key, p => p.Value.Id);
        var holds = await LiveWallHolds.Query(db, source.Id, source.CurrentGeneration, livePanels)
            .AsNoTracking()
            .ToListAsync(ct);
        var map = holds.ToDictionary(h => h.Id, _ => Guid.NewGuid());
        foreach (var hold in holds)
        {
            db.Holds.Add(Copy(hold, map, panelIds, demoId));
        }

        await AddLinksAsync(db, source.Id, map, demoId, dates, ct);
        return new DemoLiveWall(map, panels, withheld);
    }

    private static Hold Copy(Hold h, Dictionary<Guid, Guid> holds, Dictionary<Guid, Guid> panels, Guid demoId) => new()
    {
        Id = holds[h.Id],
        WallId = demoId,
        WallPanelId = h.WallPanelId is { } panel ? panels[panel] : null,
        StackedOnHoldId = h.StackedOnHoldId is { } under && holds.TryGetValue(under, out var to) ? to : null,
        X = h.X,
        Y = h.Y,
        Radius = h.Radius,
        ShapePoints = h.ShapePoints?.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy }).ToList(),
        ShapeControlPoints = h.ShapeControlPoints?.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy }).ToList(),
        ShapeHoles = ShapePoint.CloneRings(h.ShapeHoles),
        Color = h.Color,
        Material = h.Material,
        Category = h.Category,
        HandType = h.HandType,
        IsOnKickboard = h.IsOnKickboard,
        IsAutoDetected = h.IsAutoDetected,
        Confidence = h.Confidence,
        Generation = h.Generation,
        IsVirtual = h.IsVirtual,
        PullDx = h.PullDx,
        PullDy = h.PullDy,
        SqueezeDx = h.SqueezeDx,
        SqueezeDy = h.SqueezeDy,
        TurnDeg = h.TurnDeg,
        TurnFrameId = h.TurnFrameId,
        ForHand = h.ForHand,
        UseWallArrow = h.UseWallArrow,
        HoldProductId = h.HoldProductId,
        SetMemberId = h.SetMemberId,
        Mount = h.Mount,
        WidthMm = h.WidthMm,
        HeightMm = h.HeightMm,
        AreaMm2 = h.AreaMm2,
        FacetId = h.FacetId,
        PlaneAMm = h.PlaneAMm,
        PlaneBMm = h.PlaneBMm,
        OutlineSource = h.OutlineSource,
        OutlineConfidence = h.OutlineConfidence,
        MetricSource = h.MetricSource,
        FootprintMm = h.FootprintMm,
        ProtrusionMm = h.ProtrusionMm,
        VolumePlacementJson = h.VolumePlacementJson,
    };

    private static async Task<(Dictionary<Guid, DemoPanel> Map, bool Withheld)> AddPanelsAsync(
        BlocwerkDbContext db, Guid sourceId, List<Guid> live, Guid demoId, DemoLookOver lookOver, CancellationToken ct)
    {
        var map = new Dictionary<Guid, DemoPanel>();
        var withheld = false;
        foreach (var p in await db.WallPanels.AsNoTracking().Where(p => live.Contains(p.Id) && p.Photo != null).ToListAsync(ct))
        {
            var choice = lookOver.Photo(DemoLookOverKind.PanelPhoto, p.PhotoSha256);
            withheld |= choice != DemoPhotoChoice.Keep;
            var shown = choice switch
            {
                DemoPhotoChoice.LeaveOut => null,
                DemoPhotoChoice.EarlierPhoto => await EarlierAsync(db, sourceId, p, lookOver.EarlierPhoto(p.PhotoSha256), ct),
                _ => p,
            };
            var photo = DemoPhotos.Clean(shown?.Photo);
            var copy = new WallPanel
            {
                WallId = demoId,
                Col = p.Col,
                Row = p.Row,
                Photo = photo,
                PhotoContentType = photo is null ? null : shown!.PhotoContentType,
                Generation = p.Generation,
                PhotoRevision = p.PhotoRevision,
            };
            db.WallPanels.Add(copy);

            // The source hash is the shown photo's, so the scan view finds the zoom made for exactly that photo.
            map[p.Id] = new DemoPanel(copy.Id, shown?.PhotoSha256, ContentHash.Of(photo));
        }

        return (map, withheld);
    }

    /// <summary>
    /// The earlier photo of <paramref name="live"/>'s cell the admin was shown and chose (by its hash), loaded alone; null
    /// when none was chosen or it is gone, so the panel shows no photo rather than one the admin never saw.
    /// </summary>
    private static async Task<WallPanel?> EarlierAsync(
        BlocwerkDbContext db, Guid sourceId, WallPanel live, byte[]? chosen, CancellationToken ct) =>
        chosen is null
            ? null
            : await db.WallPanels.AsNoTracking().FirstOrDefaultAsync(
                p => p.WallId == sourceId && p.Col == live.Col && p.Row == live.Row && p.Id != live.Id && p.PhotoSha256 == chosen, ct);

    private static async Task AddLinksAsync(
        BlocwerkDbContext db, Guid sourceId, Dictionary<Guid, Guid> holds, Guid demoId, DemoDates dates, CancellationToken ct)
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
                CreatedAt = dates.Blur(link.CreatedAt),
            });
        }
    }
}
