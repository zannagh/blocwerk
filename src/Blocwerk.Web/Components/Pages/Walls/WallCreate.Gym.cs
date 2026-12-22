// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The new-wall form inside a gym (<c>/gyms/{id}/walls/create</c>), for the people who run it: the same form, plus what
/// its owner confirms, as a gym's wall is public. The server checks all of it again.
/// </summary>
public partial class WallCreate
{
    private GymView? gym;
    private bool gymMissing;
    private bool visitorsSee;
    private bool photosLookedOver;
    private bool settersAgreed;

    /// <summary>Gets or sets the gym the wall is added to, or null for a home wall.</summary>
    [Parameter]
    public Guid? GymId { get; set; }

    [Inject]
    private IGymService Gyms { get; set; } = default!;

    private PublicWallChecklist Checklist => new(visitorsSee, photosLookedOver, settersAgreed);

    private bool GymReady => GymId is null || (gym is not null && Checklist.IsComplete);

    private string KeepName => GymId is { } id ? $"wall-create-{id}" : "wall-create";

    private string OwnPath => GymId is { } id ? $"/gyms/{id}/walls/create" : "/walls/create";

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        // Another gym in the same page: what was confirmed for the one before does not count for it.
        if (GymId != gym?.Id)
        {
            (gym, gymMissing, visitorsSee, photosLookedOver, settersAgreed) = (null, false, false, false, false);
        }

        if (GymId is not { } id)
        {
            return;
        }

        try
        {
            gym = await Gyms.GetAsync(id) is { MyRole: GymRole.Admin or GymRole.Moderator, IsHidden: false } mine ? mine : null;
        }
        catch (UnauthorizedAccessException)
        {
            gym = null;
        }

        gymMissing = gym is null;
    }
}
