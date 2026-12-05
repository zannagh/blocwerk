// <copyright file="NewHoldTriageFits.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Services;

/// <summary>
/// Reports the discarded inside detections that may be the old hold they lie in, found again
/// (<see cref="NewHoldTriageGeometry.InsideCarried"/>: place, size and colour fit), each with what the old photo says at
/// the spot, asked with the detection's own radius (null without an old photo, a probe or an answer). The discard itself is
/// left alone here: the session decides what a fit becomes, and how much the old photo's answer counts there.
/// </summary>
internal static class NewHoldTriageFits
{
    /// <summary>Reports the fits, each with the old photo's score at the spot.</summary>
    /// <param name="input">The panel's triage input.</param>
    /// <param name="aligned">Whether the staged photo is aligned with the old one.</param>
    /// <param name="candidates">The inside detections whose place, size and colour fit, with the old hold each lies in.</param>
    /// <param name="presence">The presence probe, or null.</param>
    /// <param name="fits">Collects the fits.</param>
    public static void Resolve(
        NewHoldTriageInput input,
        bool aligned,
        IReadOnlyList<(TriageCandidate Candidate, TriageOutline Old)> candidates,
        Func<IReadOnlyList<PresenceQuery>, IReadOnlyList<double?>>? presence,
        ICollection<TriageFit>? fits)
    {
        // Asked also without a place to report to: the prefetching pass only collects the questions.
        var asked = candidates.Select(c => (c.Candidate, c.Old, Query: aligned && presence is not null ? Query(input, c.Candidate) : null)).ToList();
        var queries = asked.Where(a => a.Query is not null).Select(a => a.Query!.Value).ToList();
        var scores = presence is null || queries.Count == 0 ? [] : presence(queries);
        var next = 0;
        foreach (var (candidate, old, query) in asked)
        {
            var score = query is null || next >= scores.Count ? null : scores[next++];
            // The geometry reports a fit only for an old hold no detection carries, which has its id.
            fits?.Add(new TriageFit(candidate.Id, old.OldHoldId!.Value, score));
        }
    }

    private static PresenceQuery? Query(NewHoldTriageInput input, TriageCandidate c)
    {
        if (LocalAffine.Predict(input.NewToOld, c.X, c.Y) is not { } old)
        {
            return null;
        }

        var scale = LocalAffine.Scale(input.NewToOld, c.X, c.Y) ?? 1;
        return new PresenceQuery(c.X, c.Y, old.X, old.Y, scale, c.RadiusPx);
    }
}
