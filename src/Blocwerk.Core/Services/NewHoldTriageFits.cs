// <copyright file="NewHoldTriageFits.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Services;

/// <summary>
/// Settles the discarded inside detections that may be the old hold they lie in, found again
/// (<see cref="NewHoldTriageGeometry.InsideCarried"/>): place, size and colour fit; the old photo must also show the same at
/// the spot, asked with the detection's own radius. Without that answer (no old photo, no probe, a spot at the frame) it
/// stays a plain inside detection. The discard itself is left alone here: the session decides what a fit becomes.
/// </summary>
internal static class NewHoldTriageFits
{
    /// <summary>Reports the fits the old photo confirms.</summary>
    /// <param name="input">The panel's triage input.</param>
    /// <param name="aligned">Whether the staged photo is aligned with the old one.</param>
    /// <param name="candidates">The inside detections whose place, size and colour fit, with the old hold each lies in.</param>
    /// <param name="presence">The presence probe, or null.</param>
    /// <param name="fits">Collects the confirmed fits.</param>
    public static void Resolve(
        NewHoldTriageInput input,
        bool aligned,
        IReadOnlyList<(TriageCandidate Candidate, TriageOutline Old)> candidates,
        Func<IReadOnlyList<PresenceQuery>, IReadOnlyList<double?>>? presence,
        ICollection<TriageFit>? fits)
    {
        // Asked also without a place to report to: the prefetching pass only collects the questions.
        if (presence is null || !aligned || candidates.Count == 0)
        {
            return;
        }

        var asked = candidates.Select(c => (c.Candidate, c.Old, Query: Query(input, c.Candidate))).Where(a => a.Query is not null).ToList();
        if (asked.Count == 0)
        {
            return;
        }

        var scores = presence(asked.Select(a => a.Query!.Value).ToList());
        for (var i = 0; i < asked.Count && i < scores.Count; i++)
        {
            if (scores[i] is { } score && score >= NewHoldTriage.SameAsOldScore && asked[i].Old.OldHoldId is { } oldId)
            {
                fits?.Add(new TriageFit(asked[i].Candidate.Id, oldId, score));
            }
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
