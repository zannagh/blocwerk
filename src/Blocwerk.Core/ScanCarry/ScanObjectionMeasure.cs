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
        var byOld = pairs.GroupBy(p => p.OldId).ToDictionary(g => g.Key, g => g.First());
        var twins = links.SelectMany(l => new[] { (l.A, l.B), (l.B, l.A) }).GroupBy(l => l.Item1).ToDictionary(g => g.Key, g => g.First().Item2);
        var facts = new Dictionary<Guid, ScanObjectionFacts>();
        foreach (var a in asked)
        {
            var pair = byOld.GetValueOrDefault(a.OldId);
            var from = old.GetValueOrDefault(a.OldId);
            var to = now.GetValueOrDefault(a.NewId);
            facts[a.OldId] = new ScanObjectionFacts(
                a.Reason, pair?.Confidence ?? a.Confidence, pair?.Sure, pair?.Colour, SpotOffset(from, to, shifts), SizeRatio(from, to),
                TwinsApart(a, twins, byOld, now));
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

    private static double? TwinsApart(
        ScanProposal asked, IReadOnlyDictionary<Guid, Guid> twins, IReadOnlyDictionary<Guid, ScanPair> byOld, IReadOnlyDictionary<Guid, ScanSpot> now) =>
        twins.TryGetValue(asked.OldId, out var twin) && byOld.TryGetValue(twin, out var other)
        && now.TryGetValue(asked.NewId, out var x) && now.TryGetValue(other.NewId, out var y) && x.FacetId is not null && x.FacetId == y.FacetId
            ? x.DistanceTo(y.A, y.B)
            : null;
}
