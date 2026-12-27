// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The star on a gym's page.</summary>
public partial class GymPage
{
    private bool starFailed;

    private async Task SetFavouriteAsync(bool on)
    {
        starFailed = !await GymStarToggle.TryAsync(Preferences, GymId, on, Log);
        if (!starFailed)
        {
            favourite = on;
        }
    }
}
