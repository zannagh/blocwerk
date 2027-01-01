// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// What the wall's activity card (<see cref="WallPage.WallActivityCard"/>) shows, for members only: a share link and a kiosk tablet with nobody picked get "Sign in to see"
/// (the tablet reads activity per boulder instead). Its bylines go through the feed's
/// author rule, so an erased or system author reads as Ghost.
/// </summary>
public partial class WallDetail
{
    private async Task LoadActivity(int page)
    {
        _activityPage = page;
        var (items, total) = await ActivityLogService.GetWallActivityAsync(WallId, page);
        _activityItems = items;
        _activityTotal = total;
    }

    private Task ShowNewerActivity() => LoadActivity(_activityPage - 1);

    private Task ShowOlderActivity() => LoadActivity(_activityPage + 1);
}
