// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

public partial class BoulderDetail
{
    [Inject]
    private ISectionBoulderService SectionBoulders { get; set; } = null!;

    // An address made of a section and its boulder, as an older link or push has it, leads to the boulder's own page. Whoever
    // may not read it there gets the same "not found" as for a boulder that does not exist.
    private async Task LeadToSectionAsync()
    {
        if (_boulder is not null || _currentUserId == Guid.Empty || KioskContext.IsKiosk || !string.IsNullOrEmpty(ShareToken))
        {
            return;
        }

        if (await SectionBoulders.GetAsync(BoulderId) is { } found && found.SectionId == WallId)
        {
            Navigation.NavigateTo(SectionBoulderPage.Href(found.GymId, BoulderId), replace: true);
        }
    }
}
