// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The new face's highlight "Usage". Its holds go to the browser only while it is on: they are all holds of the photo. The
/// boulders are read once for it and for the picked hold's card, and let go of when neither shows them.
/// </summary>
public partial class WallPhotoEditor
{
    /// <summary>Which boulders use which hold. Not the deleting tools' copy: those ask for the newest.</summary>
    private Dictionary<Guid, List<HoldUsageRef>>? shownUsage;

    private bool shownUsageAsked;
    private bool shownUsageFailed;

    private bool usageHighlighted => chosenHighlight == WallUsageHighlight.Key && UsageOffered;

    private bool layerHeat;

    private bool HeatShown => layerHeat && UsageOffered;

    /// <summary>All holds' boulders are shown somewhere, not only the picked hold's.</summary>
    private bool AllUsageShown => usageHighlighted || HeatShown;

    private int HeatMax => shownUsage is { Count: > 0 } ? shownUsage.Values.Max(boulders => boulders.Count) : 0;

    private List<WallHeatPoint> HeatPoints =>
        [.. HoldsOnPhoto.Select(h => new WallHeatPoint(h.X, h.Y, h.Radius, ShownUsageOf(h).Count)).Where(p => p.C > 0)];

    private bool UsageOffered => HasNewFace && OnRequestHoldUsage is not null;

    private WallHighlight UsageHighlight => WallUsageHighlight.Of(
        HoldsOnPhoto,
        usageHighlighted ? shownUsage : null,
        shownUsageFailed);

    private List<HoldUsageRef> ShownUsageOf(Hold hold) =>
        shownUsage is not null && shownUsage.TryGetValue(hold.Id, out var boulders) ? boulders : [];

    private void ToggleHeat()
    {
        layerHeat = !layerHeat;
        shownUsageAsked &= shownUsage is not null;      // the render after this reads it
        if (!AllUsageShown && !HasPhoneFace)
        {
            shownUsage = null;
        }
    }

    /// <summary>Another highlight is on.</summary>
    private async Task ShownUsageForHighlightAsync()
    {
        shownUsageAsked = false;
        if (usageHighlighted || !(HasPhoneFace || HeatShown))
        {
            shownUsage = null;      // read afresh: boulders may have changed since; or nobody needs it now
        }

        await LoadShownUsageAsync();
    }

    /// <summary>Once for all holds, when the highlight is on or a hold is picked, whose card names them. Both do without when it cannot be read.</summary>
    private async Task LoadShownUsageAsync()
    {
        if (shownUsageAsked || OnRequestHoldUsage is null || !(AllUsageShown || (HasPhoneFace && _selectedHoldId is not null)))
        {
            return;
        }

        (shownUsageAsked, shownUsageFailed) = (true, false);
        try
        {
            var read = await OnRequestHoldUsage();
            shownUsage = AllUsageShown || HasPhoneFace ? read : null;      // turned off meanwhile: nobody shows it
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            shownUsageFailed = true;
            Logger.LogWarning(ex, "The boulders of the holds could not be read");
        }

        StateHasChanged();
    }

    /// <summary>To be read again. A highlight keeps what it shows until then.</summary>
    private void ForgetShownUsage()
    {
        shownUsageAsked = false;
        if (!AllUsageShown)
        {
            shownUsage = null;
        }
    }
}
