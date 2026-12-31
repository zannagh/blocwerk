// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>The setting of a gym's wall that makes it a private home wall again.</summary>
public partial class GymWallCard
{
    private GymWallState? state;
    private bool busy;
    private string? error;

    /// <summary>Gets or sets the wall.</summary>
    [Parameter]
    public Guid WallId { get; set; }

    [Inject]
    private IGymWallService GymWalls { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<GymWallCard> Logger { get; set; } = null!;

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync()
    {
        // A failed read hides the card; the wall itself stays usable.
        try
        {
            state = await GymWalls.StateAsync(WallId);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The gym of wall {WallId} could not be read", WallId);
        }
    }

    /// <summary>Takes the wall out: the owner sees it again as a home wall, the gym's admin goes back to the gym.</summary>
    internal async Task TakeOutAsync()
    {
        if (busy || state is not { } shown)
        {
            return;
        }

        (busy, error) = (true, null);
        try
        {
            await GymWalls.TakeOutAsync(WallId);
            Navigation.NavigateTo(shown.IsOwner ? $"/walls/{WallId}" : $"/gyms/{shown.GymId}", forceLoad: true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException or UserFacingException)
        {
            error = ex.Message;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Wall {WallId} could not be taken out of its gym", WallId);
            error = "That didn't work. Reload the page and try again.";
        }
        finally
        {
            busy = false;
        }
    }

    private static string Question(GymWallState shown) =>
        $"Take this wall out of {shown.GymName}? It becomes a private home wall: its members and everything logged on it stay, "
        + "visitors can't read it any more, and the gym's admins and moderators lose their rights on it unless they are members. "
        + "People with a share link can still read it. "
        + (shown.IsOwner ? "It can't be put back into the gym." : "It stays with its owner and can't be put back into the gym.");
}
