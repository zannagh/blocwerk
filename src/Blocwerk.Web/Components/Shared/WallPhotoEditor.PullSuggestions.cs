// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared.HoldTools;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The pull directions a model suggests (<see cref="Hold.GetProposedPull"/>), while the Pull tool is on: drawn apart from the
/// ones somebody set, to keep, to turn (as any direction is drawn) or to remove. All of it is a pending edit like the rest.
/// </summary>
public partial class WallPhotoEditor
{
    private List<Hold> SuggestedPulls =>
        [.. Holds.Where(h => (h.KeptUnconfirmedGeneration is null || DrawsKept) && h.GetProposedPull() is not null)];

    /// <summary>The suggestions on the overlay. Not in Squeeze mode, which is about something else.</summary>
    private RenderFragment? PullSuggestionOverlay => CanEdit && _mode == HoldTouchupTool.Pull && !squeezeMode && SuggestedPulls is { Count: > 0 } suggested
        ? builder =>
        {
            builder.OpenComponent<HoldPullSuggestions>(0);
            builder.AddComponentParameter(1, nameof(HoldPullSuggestions.Suggested), suggested);
            builder.AddComponentParameter(2, nameof(HoldPullSuggestions.ChosenId), pullHoldId);
            builder.CloseComponent();
        }
        : null;

    /// <summary>The part of the Pull tool's row about suggestions: the chosen hold's, or all of them while none is chosen.</summary>
    private RenderFragment? PullSuggestionRow
    {
        get
        {
            var suggested = SuggestedPulls;
            if (suggested.Count == 0 || squeezeMode)
            {
                return null;
            }

            var mark = PullHold is { } hold ? HoldPullSuggestion.MarkOf(hold) : null;
            var chosen = PullHold is not null;
            return builder =>
            {
                builder.OpenComponent<HoldPullSuggestionRow>(0);
                builder.AddComponentParameter(1, nameof(HoldPullSuggestionRow.Chosen), chosen);
                builder.AddComponentParameter(2, nameof(HoldPullSuggestionRow.Mark), mark);
                builder.AddComponentParameter(3, nameof(HoldPullSuggestionRow.Marks), suggested.Select(HoldPullSuggestion.MarkOf).OfType<string>().ToList());
                builder.AddComponentParameter(4, nameof(HoldPullSuggestionRow.OnKeep), EventCallback.Factory.Create(this, KeepPull));
                builder.AddComponentParameter(5, nameof(HoldPullSuggestionRow.OnRemove), EventCallback.Factory.Create(this, RemoveSuggestedPull));
                builder.AddComponentParameter(6, nameof(HoldPullSuggestionRow.OnKeepSure), EventCallback.Factory.Create(this, KeepSurePulls));
                builder.CloseComponent();
            };
        }
    }

    private void KeepPull()
    {
        if (PullHold is { } hold && hold.GetProposedPull() is { } suggested)
        {
            WritePull(hold, suggested.Dx, suggested.Dy);
        }
    }

    private void RemoveSuggestedPull()
    {
        if (PullHold is not { } hold || hold.GetProposedPull() is null)
        {
            return;
        }

        TakeSnapshot();
        hold.DropProposedPull();
        _updatedHoldIds.Add(hold.Id);
    }

    /// <summary>Keeps every suggestion the model is sure of, as one step; guesses are looked at one by one.</summary>
    private void KeepSurePulls()
    {
        var sure = SuggestedPulls.Where(h => HoldPullSuggestion.MarkOf(h) == HoldPullSuggestion.Sure).ToList();
        if (sure.Count == 0)
        {
            return;
        }

        TakeSnapshot();
        foreach (var hold in sure)
        {
            var suggested = hold.GetProposedPull()!;
            hold.SetPull(PullArrowOf(hold, suggested.Dx, suggested.Dy));
            _updatedHoldIds.Add(hold.Id);
        }
    }
}
