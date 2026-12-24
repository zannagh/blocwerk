// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldHistory;

/// <summary>One edit of the working copy: the touched holds and the six lists, before and after.</summary>
internal sealed record WallEditStep(IReadOnlyList<HoldChange> Changes, EditLists Before, EditLists After)
{
    /// <summary>Whether nothing differs.</summary>
    public bool IsEmpty => Changes.Count == 0 && Before.SameAs(After);

    /// <summary>Takes the step back (<paramref name="undo"/>) or does it again.</summary>
    public void Apply(List<Hold> holds, EditLists lists, bool undo)
    {
        var comingBack = new List<HoldChange>();
        foreach (var change in Changes)
        {
            var target = undo ? change.Before : change.After;
            var present = holds.FindIndex(h => h.Id == change.Instance.Id);
            if (target is null)
            {
                if (present >= 0)
                {
                    holds.RemoveAt(present);
                }
            }
            else if (present >= 0)
            {
                HoldFields.Write(target, holds[present]);
            }
            else
            {
                HoldFields.Write(target, change.Instance);
                comingBack.Add(change);
            }
        }

        foreach (var change in comingBack.OrderBy(c => c.Index))
        {
            holds.Insert(Math.Clamp(change.Index, 0, holds.Count), change.Instance);
        }

        (undo ? Before : After).WriteTo(lists);
    }

    /// <summary>
    /// This step and <paramref name="next"/> as one, when it changes no other fields of the same single hold (a slider on its
    /// way, whose first move also drops the pocket holes); null when they are two steps.
    /// </summary>
    public WallEditStep? MergedWith(WallEditStep next)
    {
        if (Changes is not [{ Before: { } first, After: { } middle } mine]
            || next.Changes is not [{ Before: { } from, After: { } last } theirs]
            || mine.Instance.Id != theirs.Instance.Id
            || !HoldFields.Differences(first, middle).IsSupersetOf(HoldFields.Differences(from, last)))
        {
            return null;
        }

        IReadOnlyList<HoldChange> changes = HoldFields.Same(first, last) ? [] : [mine with { After = last }];
        return new WallEditStep(changes, Before, next.After);
    }
}
