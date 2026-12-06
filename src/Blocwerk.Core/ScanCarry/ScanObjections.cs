// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>
/// What speaks against a pair the photo matcher picked. The 3D scan never makes a link: without an objection the photo's
/// pick stands, and a hold the photo matcher did not find stays kept as in any update. The limits were fixed before they
/// were tested. Pure.
/// </summary>
public static class ScanObjections
{
    /// <summary>Below this the matcher is unsure.</summary>
    public const double MinConfidence = 0.45;

    internal const double MaxColour = 30;
    internal const double FarMm = 60;
    internal const double AtSpotMm = 20;
    internal const double MaxSizeRatio = 3.0;
    internal const double MaxApartMm = 300;
    private const int ShiftNeighbours = 25;
    private const int MinShiftPairs = 5;

    /// <summary>The pairs to ask about, with the reason.</summary>
    /// <param name="pairs">The photo matcher's pairs.</param>
    /// <param name="old">Old holds with a wall position; empty when positions are not comparable.</param>
    /// <param name="now">New detections with a wall position; empty when positions are not comparable.</param>
    /// <param name="links">Pairs of old holds that are one hold on two photos.</param>
    /// <returns>The objections.</returns>
    public static IReadOnlyList<ScanProposal> Find(
        IReadOnlyList<ScanPair> pairs, IReadOnlyDictionary<Guid, ScanSpot> old, IReadOnlyDictionary<Guid, ScanSpot> now, IEnumerable<(Guid A, Guid B)> links)
    {
        var shifts = Shifts(pairs, old, now);
        var found = new Dictionary<Guid, ScanReason>();
        foreach (var pair in pairs)
        {
            if (Against(pair, old, now, shifts) is { } reason)
            {
                found[pair.OldId] = reason;
            }
        }

        var standing = pairs.Where(p => !found.ContainsKey(p.OldId)).ToDictionary(p => p.OldId, p => p.NewId);
        foreach (var (a, b) in links)
        {
            if (standing.TryGetValue(a, out var newA) && standing.TryGetValue(b, out var newB) && FarApart(newA, newB, now))
            {
                (found[a], found[b]) = (ScanReason.PhotosDisagree, ScanReason.PhotosDisagree);
            }
        }

        return pairs.Where(p => found.ContainsKey(p.OldId))
            .Select(p => new ScanProposal(p.OldId, p.NewId, found[p.OldId], p.Confidence))
            .ToList();
    }

    private static ScanReason? Against(
        ScanPair pair, IReadOnlyDictionary<Guid, ScanSpot> old, IReadOnlyDictionary<Guid, ScanSpot> now,
        ILookup<(Guid? Panel, string Facet), (ScanSpot At, double Da, double Db)> shifts)
    {
        if (!pair.SameSpot && (!pair.Sure || pair.Confidence < MinConfidence))
        {
            return ScanReason.PhotoUnsure;
        }

        if (pair.Colour > MaxColour && (pair.SameSpot || !ScanChalk.Tolerates(pair)))
        {
            return ScanReason.Colour;
        }

        if (!old.TryGetValue(pair.OldId, out var from) || !now.TryGetValue(pair.NewId, out var to))
        {
            return null;
        }

        if (SpotDiffers(from, pair.NewId, to, now, shifts))
        {
            return ScanReason.SpotDiffers;
        }

        return from.HalfMm is { } x && to.HalfMm is { } y && Math.Max(x, y) / Math.Min(x, y) > MaxSizeRatio ? ScanReason.Size : null;
    }

    /// <summary>The pick is far from where the old hold should be, while the nearest new hold of the photo is right there.</summary>
    private static bool SpotDiffers(
        ScanSpot from, Guid newId, ScanSpot to, IReadOnlyDictionary<Guid, ScanSpot> now,
        ILookup<(Guid? Panel, string Facet), (ScanSpot At, double Da, double Db)> shifts)
    {
        if (from.FacetId is not { } facet || to.FacetId != facet)
        {
            return false;
        }

        if (Expected(from, to.PanelId, facet, shifts) is not { } expected)
        {
            return false;
        }

        var (a, b) = expected;
        if (to.DistanceTo(a, b) <= FarMm)
        {
            return false;
        }

        var nearest = now.Where(n => n.Value.PanelId == to.PanelId && n.Value.FacetId == facet).MinBy(n => n.Value.DistanceTo(a, b));
        return nearest.Key != newId && nearest.Value.DistanceTo(a, b) <= AtSpotMm;
    }

    /// <summary>
    /// Where the old hold should be on the new photo: its old wall position plus the median shift of the nearest sure pairs on
    /// the same photo and facet; null with too few of them.
    /// </summary>
    internal static (double A, double B)? Expected(
        ScanSpot from, Guid? panel, string facet, ILookup<(Guid? Panel, string Facet), (ScanSpot At, double Da, double Db)> shifts)
    {
        var near = shifts[(panel, facet)].OrderBy(s => s.At.DistanceTo(from.A, from.B)).Take(ShiftNeighbours).ToList();
        return near.Count < MinShiftPairs ? null : (from.A + Median(near.Select(s => s.Da)), from.B + Median(near.Select(s => s.Db)));
    }

    /// <summary>How far each sure pair moved between the two visits, per new photo and facet: the wall positions' own difference.</summary>
    internal static ILookup<(Guid? Panel, string Facet), (ScanSpot At, double Da, double Db)> Shifts(
        IReadOnlyList<ScanPair> pairs, IReadOnlyDictionary<Guid, ScanSpot> old, IReadOnlyDictionary<Guid, ScanSpot> now) =>
        pairs.Where(p => !p.SameSpot && p.Sure && p.Confidence >= MinConfidence && old.ContainsKey(p.OldId) && now.ContainsKey(p.NewId))
            .Select(p => (Old: old[p.OldId], New: now[p.NewId]))
            .Where(p => p.Old.FacetId is not null && p.Old.FacetId == p.New.FacetId)
            .ToLookup(p => (p.New.PanelId, p.New.FacetId!), p => (p.Old, p.New.A - p.Old.A, p.New.B - p.Old.B));

    private static bool FarApart(Guid a, Guid b, IReadOnlyDictionary<Guid, ScanSpot> now) =>
        now.TryGetValue(a, out var x) && now.TryGetValue(b, out var y) && x.FacetId is not null && x.FacetId == y.FacetId
        && x.DistanceTo(y.A, y.B) > MaxApartMm;

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
