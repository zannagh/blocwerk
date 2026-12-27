// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The star on a gym's page.</summary>
public partial class GymPage
{
    private async Task SetFavouriteAsync(bool on)
    {
        try
        {
            await Preferences.SetFavouriteAsync(GymId, on);
            favourite = on;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex.Message == GymService.NotFoundMessage)
        {
            // Hidden from this reader since the page was read: the star stays as it was.
        }
    }
}
