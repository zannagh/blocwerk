// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.ScanCarry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The update from a 3D scan's photos: staged, matched and promoted like any photo update. The scan only adds where each
/// detection is on the wall, and with it objections to some pairs; it makes no link of its own.
/// </summary>
public partial class WallBigUpdateService
{
    /// <summary>The refusal while the wall's scan setting is off.</summary>
    public const string ScanUpdatesOff = "3D scan updates are switched off in this wall's settings.";

    /// <summary>The refusal of a scan made with another wall model.</summary>
    public const string ScanOfAnotherModel = "This scan was processed with a wall model that is not the wall's current one.";

    /// <summary>The refusal of a scan that leaves a panel of the wall out.</summary>
    public const string ScanNeedsEveryPanel = "The scan has no picture for one of the wall's panels, so that panel would keep holds from before.";

    /// <inheritdoc/>
    public Task<BigUpdateSession> StageScanAsync(Guid wallId, IReadOnlyList<BigUpdatePhoto> panels, Guid modelId) =>
        StageAsync(wallId, panels, takeOverExisting: false, fullRevision: false, modelId);

    private static async Task<Guid?> ScanModelIdAsync(BlocwerkDbContext db, Guid wallId) =>
        (await WallUpdateSessions.FindOpenAsync(db, wallId))?.ScanModelId;

    private static Task<bool> IsActiveModelAsync(BlocwerkDbContext db, Guid wallId, Guid modelId) =>
        db.WallGeometryModels.AnyAsync(m => m.Id == modelId && m.WallId == wallId && m.IsActive);

    private static async Task EnsureScanFitsWallAsync(BlocwerkDbContext db, Wall wall, IReadOnlyList<BigUpdatePhoto> panels, Guid modelId)
    {
        if (wall.UpdateMode != WallUpdateMode.Scan)
        {
            throw new UserFacingException(ScanUpdatesOff);
        }

        if (!await IsActiveModelAsync(db, wall.Id, modelId))
        {
            throw new UserFacingException(ScanOfAnotherModel);
        }

        var covered = panels.Select(p => (p.Col, p.Row)).ToHashSet();
        var positions = await LoadPanelPositionsAsync(db, wall.Id);
        var live = await LiveWallHolds.LoadPanelIdsAsync(db, wall.Id);
        if (live.Any(id => positions.TryGetValue(id, out var at) && !covered.Contains(at)))
        {
            throw new UserFacingException(ScanNeedsEveryPanel);
        }
    }

    /// <summary>
    /// A scan update is matched like any other; then the pairs something speaks against (<see cref="ScanObjections"/>) are
    /// taken apart again: the old hold stays as it was and is asked about in the look-over. A photo update is left alone.
    /// </summary>
    private async Task<BigUpdateSession> WithScanObjectionsAsync(BlocwerkDbContext db, Wall wall, BigUpdateSession session)
    {
        if (await ScanModelIdAsync(db, wall.Id) is not { } modelId || session.Carryover.Count == 0)
        {
            return session;
        }

        // A hand-placed hold's merge has a card of its own.
        var merged = (session.HandPlacedMerges ?? []).Select(m => m.OldHoldId).ToHashSet();
        var ids = session.Carryover.SelectMany(p => new[] { p.OldHoldId, p.NewHoldId }).ToHashSet();
        var panels = (session.CarriedPanels ?? []).Select(p => p.StagedPanelId).ToList();
        var holds = await db.Holds.AsNoTracking()
            .Where(h => h.WallId == wall.Id && (ids.Contains(h.Id) || (h.WallPanelId != null && panels.Contains(h.WallPanelId.Value))))
            .ToDictionaryAsync(h => h.Id);
        var sizes = await LoadStagedPhotoSizesAsync(db, panels);
        var pairs = await ScanPairsAsync(db, wall, session, session.Carryover.Where(p => !merged.Contains(p.OldHoldId)).ToList(), holds, sizes);
        var comparable = await IsActiveModelAsync(db, wall.Id, modelId);
        var links = (await db.HoldLinks.AsNoTracking().Where(l => l.WallId == wall.Id && l.Kind == HoldLinkKind.Same)
            .Select(l => new { l.HoldAId, l.HoldBId }).ToListAsync()).Select(l => (l.HoldAId, l.HoldBId));
        var asked = ScanObjections.Find(
            pairs,
            comparable ? OldSpots(session.Carryover.Select(p => holds[p.OldHoldId])) : new Dictionary<Guid, ScanSpot>(),
            comparable ? NewSpots(holds.Values.Where(h => h.WallPanelId is { } p && panels.Contains(p)), sizes) : new Dictionary<Guid, ScanSpot>(),
            links);
        logger.LogInformation(
            "Scan update of wall {WallId}: {Linked} pairs stand ({Clear} clear by the photos alone), {Asked} are asked about: {Reasons}",
            wall.Id, session.Carryover.Count - asked.Count, pairs.Count(p => p.Clear), asked.Count,
            string.Join(", ", asked.GroupBy(a => a.Reason).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
        return Apart(session, asked);
    }

    private static BigUpdateSession Apart(BigUpdateSession session, IReadOnlyList<ScanProposal> asked)
    {
        var apart = asked.Select(a => (a.OldId, a.NewId)).ToHashSet();
        var old = asked.Select(a => a.OldId).ToHashSet();
        var centre = (session.CarriedPanels ?? []).FirstOrDefault(p => p.StagedPanelId == session.CenterPanelId)?.OldHolds.Select(h => h.Id).ToHashSet() ?? [];
        return session with
        {
            Carryover = session.Carryover.Where(p => !apart.Contains((p.OldHoldId, p.NewHoldId))).ToList(),
            NewCenterHoldIds = [.. session.NewCenterHoldIds, .. asked.Where(a => centre.Contains(a.OldId)).Select(a => a.NewId)],
            Looks = session.Looks?.Where(l => !old.Contains(l.OldHoldId)).ToList(),
            ScanProposals = asked,
        };
    }

    /// <summary>The pairs with how far their colours are apart, each new photo's general difference from the old one removed.</summary>
    private static async Task<List<ScanPair>> ScanPairsAsync(
        BlocwerkDbContext db, Wall wall, BigUpdateSession session, List<CarryoverProposal> proposals,
        IReadOnlyDictionary<Guid, Hold> holds, IReadOnlyDictionary<Guid, (int Width, int Height)> sizes)
    {
        var result = new List<ScanPair>();
        foreach (var panel in proposals.GroupBy(p => (Old: holds[p.OldHoldId].WallPanelId, New: holds[p.NewHoldId].WallPanelId)))
        {
            var oldPhoto = await db.WallPanels.Where(p => p.Id == panel.Key.Old).Select(p => p.Photo).FirstOrDefaultAsync() ?? wall.Photo;
            using var before = new ScanColour(oldPhoto);
            using var after = new ScanColour(await db.WallPanels.Where(p => p.Id == panel.Key.New).Select(p => p.StagedPhoto).FirstOrDefaultAsync());
            var rows = panel.Select(p => (Pair: p, Colour: Difference(before.At(holds[p.OldHoldId].X, holds[p.OldHoldId].Y), after.At(holds[p.NewHoldId].X, holds[p.NewHoldId].Y)))).ToList();
            var known = rows.Select(r => r.Colour).OfType<(double A, double B)>().ToList();
            var (a, b) = known.Count == 0 ? (0, 0) : (ScanColour.Median(known.Select(k => k.A)), ScanColour.Median(known.Select(k => k.B)));
            var size = panel.Key.New is { } id && sizes.TryGetValue(id, out var s) ? s : ((int Width, int Height)?)null;
            foreach (var (pair, raw) in rows)
            {
                double? colour = raw is { } c ? Math.Sqrt(((c.A - a) * (c.A - a)) + ((c.B - b) * (c.B - b))) : null;
                var clear = ScanSamePlace.IsClear(
                    holds[pair.OldHoldId], session.CarriedWarpPositions?.GetValueOrDefault(pair.OldHoldId),
                    session.CarriedWarpShapes?.GetValueOrDefault(pair.OldHoldId), holds[pair.NewHoldId], size, colour);
                result.Add(new ScanPair(pair.OldHoldId, pair.NewHoldId, pair.Confidence, !pair.Unsure, colour, clear));
            }
        }

        return result;
    }

    private static (double A, double B)? Difference((double A, double B)? before, (double A, double B)? after) =>
        before is { } x && after is { } y ? (y.A - x.A, y.B - x.B) : null;

    private static Dictionary<Guid, ScanSpot> OldSpots(IEnumerable<Hold> holds) =>
        holds.Where(h => h is { FacetId: not null, PlaneAMm: not null, PlaneBMm: not null }).DistinctBy(h => h.Id).ToDictionary(
            h => h.Id,
            h => new ScanSpot(h.WallPanelId, h.FacetId, h.PlaneAMm!.Value, h.PlaneBMm!.Value, h is { WidthMm: { } w, HeightMm: { } t } ? Math.Max(w, t) / 2 : null));

    private static Dictionary<Guid, ScanSpot> NewSpots(IEnumerable<Hold> holds, IReadOnlyDictionary<Guid, (int Width, int Height)> sizes)
    {
        var spots = new Dictionary<Guid, ScanSpot>();
        foreach (var panel in holds.Where(h => h is { FacetId: not null, PlaneAMm: not null, PlaneBMm: not null }).GroupBy(h => h.WallPanelId!.Value))
        {
            var map = new ScanPanelMap(panel.Select(h => (h.X, h.Y, h.FacetId!, h.PlaneAMm!.Value, h.PlaneBMm!.Value)));
            var size = sizes.TryGetValue(panel.Key, out var s) ? s : (Width: 1, Height: 1);
            foreach (var h in panel)
            {
                spots[h.Id] = new ScanSpot(
                    panel.Key, h.FacetId, h.PlaneAMm!.Value, h.PlaneBMm!.Value, map.HalfMm(h.FacetId, h.X, h.Y, h.Radius, size.Width, size.Height));
            }
        }

        return spots;
    }
}
