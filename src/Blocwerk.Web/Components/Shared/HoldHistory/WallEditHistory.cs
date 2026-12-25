// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldHistory;

/// <summary>
/// The steps of the wall editor's working copy. A step is opened before something changes and closed once it has, by
/// comparing the copy with what was known before.
/// </summary>
internal sealed class WallEditHistory(TimeProvider clock)
{
    /// <summary>How many steps can be taken back; the oldest is dropped.</summary>
    public const int MaxSteps = 100;

    private static readonly TimeSpan CoalesceWithin = TimeSpan.FromSeconds(1);

    private readonly List<WallEditStep> done = [];
    private readonly Stack<WallEditStep> undone = new();
    private KnownHolds? known;
    private DateTimeOffset? lastSlide;
    private bool open;
    private bool slider;

    public bool CanUndo => done.Count > 0;

    public bool CanRedo => undone.Count > 0;

    /// <summary>Something changes now; <paramref name="bySlider"/> when it may be the same step as the change just before.</summary>
    public void Open(List<Hold> holds, List<Hold> snapshot, EditLists lists, bool bySlider = false)
    {
        known ??= KnownHolds.Of(holds, snapshot, lists);
        open = true;
        slider = bySlider;
    }

    /// <summary>The change is made: it is a step, if anything differs.</summary>
    public void Close(List<Hold> holds, EditLists lists)
    {
        if (!open || known is null)
        {
            return;
        }

        open = false;
        if (known.Advance(holds, lists) is { } step)
        {
            Add(step);
        }
    }

    /// <summary>Takes the last step back.</summary>
    public WallEditStep? Undo(List<Hold> holds, EditLists lists)
    {
        if (done.Count == 0)
        {
            return null;
        }

        var step = done[^1];
        done.RemoveAt(done.Count - 1);
        undone.Push(step);
        Apply(step, holds, lists, undo: true);
        return step;
    }

    /// <summary>Does the step taken back last again.</summary>
    public WallEditStep? Redo(List<Hold> holds, EditLists lists)
    {
        if (!undone.TryPop(out var step))
        {
            return null;
        }

        done.Add(step);
        Apply(step, holds, lists, undo: false);
        return step;
    }

    /// <summary>A hold was changed without this being an edit.</summary>
    public void Accept(Hold hold) => known?.Accept(hold);

    /// <summary>Whether the holds are still the objects this history is about.</summary>
    public bool Matches(List<Hold> holds) => known?.Matches(holds) ?? true;

    /// <summary>Forgets all steps and what was known.</summary>
    public void Clear()
    {
        done.Clear();
        undone.Clear();
        known = null;
        lastSlide = null;
        open = false;
    }

    private void Apply(WallEditStep step, List<Hold> holds, EditLists lists, bool undo)
    {
        step.Apply(holds, lists, undo);
        known?.Advance(holds, lists);

        // The next edit is a step of its own, however soon it comes.
        lastSlide = null;
    }

    private void Add(WallEditStep step)
    {
        var now = clock.GetUtcNow();
        var soon = slider && lastSlide is { } last && now - last < CoalesceWithin;
        lastSlide = slider ? now : null;
        undone.Clear();
        if (soon && done.Count > 0 && done[^1].MergedWith(step) is { } merged)
        {
            if (merged.IsEmpty)
            {
                done.RemoveAt(done.Count - 1);
                lastSlide = null;
            }
            else
            {
                done[^1] = merged;
            }

            return;
        }

        done.Add(step);
        if (done.Count > MaxSteps)
        {
            done.RemoveAt(0);
        }
    }
}
