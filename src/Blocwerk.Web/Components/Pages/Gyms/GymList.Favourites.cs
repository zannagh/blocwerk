// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The favourites of the gym browser: on top, the home gym first.</summary>
public partial class GymList
{
    private Guid? home;

    // An extra: without it the list is as it was.
    private async Task ReadFavouritesAsync()
    {
        try
        {
            favourites = [.. await Preferences.FavouriteIdsAsync()];
            home = (await CurrentUser.GetCurrentUserAsync()).HomeGymId;
            var wanted = favourites.ToList();
            if (home is { } h)
            {
                wanted.Add(h);
            }

            top = (await ViewsAsync(wanted)).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not UnauthorizedAccessException)
        {
            favourites = [];
            top = [];
        }
    }

    // A gym that is hidden from this reader since, or gone, is left out.
    private async Task<List<GymView>> ViewsAsync(IEnumerable<Guid> ids)
    {
        var views = new List<GymView>();
        foreach (var id in ids.Distinct())
        {
            try
            {
                if (await Gyms.GetAsync(id) is { } view)
                {
                    views.Add(view);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex.Message == GymService.NotFoundMessage)
            {
                // Left out.
            }
        }

        return GymOrder.Sort(views, favourites, home).ToList();
    }

    private Guid? starFailedFor;

    private async Task SetFavouriteAsync(GymView gym, bool on)
    {
        if (!await GymStarToggle.TryAsync(Preferences, gym.Id, on, Log))
        {
            starFailedFor = gym.Id;
            return;
        }

        starFailedFor = null;
        if (on)
        {
            favourites.Add(gym.Id);
        }
        else
        {
            favourites.Remove(gym.Id);
        }

        var shown = top.Where(g => g.Id != gym.Id).ToList();
        if (on || gym.Id == home)
        {
            shown.Add(gym);
        }

        top = GymOrder.Sort(shown, favourites, home).ToList();
    }
}
