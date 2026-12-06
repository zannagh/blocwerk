// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>
/// The numbers behind each objection <see cref="ScanObjections.Find"/> made, from the same inputs, for the diagnostics:
/// diagnostics only, the objections themselves are <see cref="ScanObjections.Find"/>'s alone.
/// </summary>
public static class ScanObjectionMeasure
{
    /// <summary>The facts of each asked pair, by old hold.</summary>
    /// <param name="asked">What <see cref="ScanObjections.Find"/> returned.</param>
    /// <param name="pairs">The pairs it was given.</param>
    /// <param name="old">Old holds with a wall position.</param>
    /// <param name="now">New detections with a wall position.</param>
    /// <param name="links">Pairs of old holds that are one hold on two photos.</param>
    /// <returns>The facts by old hold id.</returns>
    public static Dictionary<Guid, ScanObjectionFacts> Of(
        IReadOnlyList<ScanProposal> asked,
        IReadOnlyList<ScanPair> pairs,
        IReadOnlyDictionary<Guid, ScanSpot> old,
        IReadOnlyDictionary<Guid, ScanSpot> now,
        IEnumerable<(Guid A, Guid B)> links)
    {
        var shifts = ScanObjections.Shifts(pairs, old, now);
        var byPair = pairs.GroupBy(p => (p.OldId, p.NewId)).ToDictionary(g => g.Key, g => g.First());

        // Find judges linked twins among the pairs no other rule objected to, in the order of the links.
        var objected = asked.Where(a => a.Reason != ScanReason.PhotosDisagree).Select(a => a.OldId).ToHashSet();
        var standing = pairs.Where(p => !objected.Contains(p.OldId)).GroupBy(p => p.OldId).ToDictionary(g => g.Key, g => g.First().NewId);
        var linkList = links.ToList();
        var facts = new Dictionary<Guid, ScanObjectionFacts>();
        foreach (var a in asked)
        {
            var pair = byPair.GetValueOrDefault((a.OldId, a.NewId));
            var from = old.GetValueOrDefault(a.OldId);
            var to = now.GetValueOrDefault(a.NewId);
            facts[a.OldId] = new ScanObjectionFacts(
                a.Reason, pair?.Confidence ?? a.Confidence, pair?.Sure, pair?.Colour, SpotOffset(from, to, shifts), SizeRatio(from, to),
                a.Reason == ScanReason.PhotosDisagree ? TwinsApart(a, linkList, standing, now) : null,
                pair?.ChalkColour);
        }

        return facts;
    }

    private static double? SpotOffset(
        ScanSpot? from, ScanSpot? to, ILookup<(Guid? Panel, string Facet), (ScanSpot At, double Da, double Db)> shifts) =>
        from?.FacetId is { } facet && to?.FacetId == facet && ScanObjections.Expected(from, to.PanelId, facet, shifts) is { } e
            ? to.DistanceTo(e.A, e.B)
            : null;

    private static double? SizeRatio(ScanSpot? from, ScanSpot? to) =>
        from?.HalfMm is { } x && to?.HalfMm is { } y && x > 0 && y > 0 ? Math.Max(x, y) / Math.Min(x, y) : null;

    /// <summary>How far apart the picks of the first link of the hold that <see cref="ScanObjections.Find"/> found disagreeing.</summary>
    private static double? TwinsApart(
        ScanProposal asked, IReadOnlyList<(Guid A, Guid B)> links, IReadOnlyDictionary<Guid, Guid> standing, IReadOnlyDictionary<Guid, ScanSpot> now)
    {
        foreach (var (a, b) in links.Where(l => l.A == asked.OldId || l.B == asked.OldId))
        {
            if (standing.TryGetValue(a, out var newA) && standing.TryGetValue(b, out var newB)
                && now.TryGetValue(newA, out var x) && now.TryGetValue(newB, out var y) && x.FacetId is not null && x.FacetId == y.FacetId
                && x.DistanceTo(y.A, y.B) > ScanObjections.MaxApartMm)
            {
                return x.DistanceTo(y.A, y.B);
            }
        }

        return null;
    }
}
