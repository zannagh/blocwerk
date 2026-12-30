// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>
/// Ties a wall's holds to what the detector found on the same photo: which proposed hold each one is, which proposals
/// are known to be wrong, and which nobody judged. Without it every wall hold would look like one a person added, and
/// every proposal like one a person deleted.
/// </summary>
public static class TrainingWallMatcher
{
    /// <summary>How much the boxes of two outlines overlap (shared over joint area) to be the same spot.</summary>
    public const double SameSpot = 0.3;

    /// <summary>
    /// The draft with its holds tied to the proposal. What the detector calls a volume becomes a volume area, as on an
    /// uploaded photo.
    /// </summary>
    public static TrainingLabels Link(TrainingLabels draft, TrainingLabels proposal)
    {
        var pairs = Pairs(draft.Holds, proposal.Holds);
        var taken = pairs.Values.Select(p => p.Id).ToHashSet();
        var wrong = (draft.NotHolds ?? []).Select(BoxOf).ToList();
        var notJudged = proposal.Holds
            .Where(p => !taken.Contains(p.Id) && !wrong.Any(w => w.Overlap(BoxOf(p)) >= SameSpot))
            .Select(p => p.Id);
        var volumes = draft.Holds.Where(h => pairs.TryGetValue(h.Id, out var p) && p.VolumeHint).ToList();
        var gone = volumes.Select(v => v.Id).ToHashSet();
        var asProposed = volumes.Select(v => v with { Id = pairs[v.Id].Id, VolumeHint = true }).ToList();
        return draft with
        {
            Holds = [.. draft.Holds.Where(h => !gone.Contains(h.Id)).Select(h => Tied(h, pairs.GetValueOrDefault(h.Id), gone))],
            Areas = [.. draft.Areas, .. TrainingAreaRules.FirstDraft(new TrainingLabels { Holds = asProposed }).Areas],
            NotHolds = null,
            NotJudged = [.. notJudged],
        };
    }

    private static TrainingHold Tied(TrainingHold hold, TrainingHold? proposed, HashSet<Guid> gone) => hold with
    {
        Origins = proposed is null ? hold.Origins : [proposed.Id],
        BoxWidth = proposed?.BoxWidth,
        BoxHeight = proposed?.BoxHeight,
        StackedOnId = hold.StackedOnId is { } on && gone.Contains(on) ? null : hold.StackedOnId,
    };

    /// <summary>One proposal per hold and one hold per proposal, the best overlaps first.</summary>
    private static Dictionary<Guid, TrainingHold> Pairs(List<TrainingHold> holds, List<TrainingHold> proposals)
    {
        var boxes = proposals.Select(p => (Proposal: p, Box: BoxOf(p))).ToList();
        var candidates = holds
            .Select(h => (h.Id, Box: BoxOf(h)))
            .SelectMany(h => boxes.Select(p => (h.Id, p.Proposal, Overlap: h.Box.Overlap(p.Box))))
            .Where(c => c.Overlap >= SameSpot)
            .OrderByDescending(c => c.Overlap);
        var pairs = new Dictionary<Guid, TrainingHold>();
        var taken = new HashSet<Guid>();
        foreach (var (hold, proposal, _) in candidates)
        {
            if (!pairs.ContainsKey(hold) && taken.Add(proposal.Id))
            {
                pairs[hold] = proposal;
            }
        }

        return pairs;
    }

    private static TrainingWallBox BoxOf(TrainingHold hold)
    {
        var outline = TrainingAreaRules.Outline(hold);
        return new TrainingWallBox(outline.Min(p => p.X), outline.Min(p => p.Y), outline.Max(p => p.X), outline.Max(p => p.Y));
    }
}
