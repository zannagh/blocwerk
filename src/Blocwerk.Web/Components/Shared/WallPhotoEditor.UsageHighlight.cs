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
    private WallHighlightBar? highlightBar;

    /// <summary>Which boulders use which hold. Not the deleting tools' copy: those ask for the newest.</summary>
    private Dictionary<Guid, List<HoldUsageRef>>? shownUsage;

    private bool shownUsageAsked;
    private bool shownUsageFailed;
    private bool usageHighlighted;

    private bool UsageOffered => HasNewFace && OnRequestHoldUsage is not null;

    /// <summary>The holds a highlight can name: one the update did not find is on the photo only while its layer is on.</summary>
    private WallHighlight UsageHighlight => WallUsageHighlight.Of(
        Holds.Where(h => h.KeptUnconfirmedGeneration is null || DrawsKept),
        usageHighlighted ? shownUsage : null,
        shownUsageFailed);

    private List<HoldUsageRef> ShownUsageOf(Hold hold) =>
        shownUsage is not null && shownUsage.TryGetValue(hold.Id, out var boulders) ? boulders : [];

    /// <summary>Whether the options name the picked hold's boulders: on a phone under More, elsewhere with the highlight.</summary>
    private bool ListsBoulders(Hold hold) => (filledScreen || usageHighlighted) && ShownUsageOf(hold).Count > 0;

    /// <summary>The browser has turned on a highlight that needs something from here, or turned one off.</summary>
    private async Task OnHighlightChosenAsync(string? key)
    {
        usageHighlighted = UsageOffered && key == WallUsageHighlight.Key;
        shownUsageAsked = false;
        if (usageHighlighted || !filledScreen)
        {
            shownUsage = null;      // read afresh: boulders may have changed since; or nobody needs it now
        }

        await LoadShownUsageAsync();
    }

    /// <summary>Once for all holds, when the highlight is on or a hold is picked on a phone. Both do without when it cannot be read.</summary>
    private async Task LoadShownUsageAsync()
    {
        if (shownUsageAsked || OnRequestHoldUsage is null || !(usageHighlighted || (filledScreen && _selectedHoldId is not null)))
        {
            return;
        }

        (shownUsageAsked, shownUsageFailed) = (true, false);
        try
        {
            shownUsage = await OnRequestHoldUsage();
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
        if (!usageHighlighted)
        {
            shownUsage = null;
        }
    }

    /// <summary>The key of today's usage view turns the highlight on, and off again.</summary>
    private Task ToggleUsageHighlightAsync() => highlightBar?.ToggleAsync(WallUsageHighlight.Key) ?? Task.CompletedTask;
}
