// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>
/// What happened to each hold between the model's proposal and the confirmed draft, worked out here and never taken
/// from the browser. A move or reshape counts only past 2 pixels or 1 % of the hold's size, to ignore tiny drags.
/// </summary>
public sealed class BundleOrigins(TrainingLabels proposal, TrainingLabels draft, BundleGeometry geometry)
{
    public const string Accepted = "accepted";
    public const string Moved = "moved";
    public const string Reshaped = "reshaped";
    public const string Relabelled = "relabelled";
    public const string Added = "added";
    public const string Merged = "merged";
    public const string Split = "split";

    /// <summary>As it is on the wall. What differs from the detection was nobody's edit here.</summary>
    public const string FromWall = "from-wall";

    private readonly Dictionary<Guid, TrainingHold> proposed = proposal.Holds.ToDictionary(h => h.Id);

    /// <summary>The proposed holds a draft hold came from.</summary>
    public IReadOnlyList<Guid> Of(TrainingHold hold) =>
        [.. (hold.Origins ?? [hold.Id]).Where(proposed.ContainsKey).Distinct().Order()];

    public IReadOnlyList<string> Actions(TrainingHold hold)
    {
        if (hold.FromWall == true)
        {
            return [FromWall];
        }

        var origins = Of(hold);
        if (origins.Count == 0)
        {
            return [Added];
        }

        var actions = new List<string>();
        if (origins.Count > 1)
        {
            actions.Add(Merged);
        }

        if (draft.Holds.Count(h => h != hold && Of(h).Intersect(origins).Any()) > 0)
        {
            actions.Add(Split);
        }

        var before = proposed[origins[0]];
        if (HasMoved(before, hold))
        {
            actions.Add(Moved);
        }

        if (HasReshaped(before, hold))
        {
            actions.Add(Reshaped);
        }

        if (before.Color != hold.Color || before.Category != hold.Category || before.Material != hold.Material || before.HandType != hold.HandType)
        {
            actions.Add(Relabelled);
        }

        return actions.Count == 0 ? [Accepted] : actions;
    }

    /// <summary>
    /// Proposed holds no draft hold or area came from: the person deleted them, or answered "not a hold" on the wall.
    /// </summary>
    public IEnumerable<TrainingHold> Rejected()
    {
        var kept = draft.Holds.SelectMany(Of).Concat(draft.Areas.Select(a => a.Id)).ToHashSet();
        var notJudged = (draft.NotJudged ?? []).ToHashSet();
        return proposal.Holds.Where(h => !kept.Contains(h.Id) && !notJudged.Contains(h.Id));
    }

    private bool HasMoved(TrainingHold before, TrainingHold after)
    {
        var (a, b) = (geometry.Point(before.X, before.Y), geometry.Point(after.X, after.Y));
        return Math.Sqrt(Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2)) > Tolerance(before);
    }

    private bool HasReshaped(TrainingHold before, TrainingHold after)
    {
        var (a, b) = (geometry.Outline(before), geometry.Outline(after));
        if (a.Length != b.Length)
        {
            return true;
        }

        // Relative to the centre, so a plain move is not also a reshape.
        var (ca, cb) = (geometry.Point(before.X, before.Y), geometry.Point(after.X, after.Y));
        var tolerance = Tolerance(before);
        return a.Zip(b).Any(p => Math.Abs((p.First[0] - ca[0]) - (p.Second[0] - cb[0])) > tolerance
            || Math.Abs((p.First[1] - ca[1]) - (p.Second[1] - cb[1])) > tolerance);
    }

    private double Tolerance(TrainingHold hold)
    {
        var box = BundleGeometry.Box(geometry.Outline(hold));
        return Math.Max(2, 0.01 * Math.Max(box[2], box[3]));
    }
}
