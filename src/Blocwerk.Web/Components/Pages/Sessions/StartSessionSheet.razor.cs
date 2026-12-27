// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>Picks the wall or the gym a session starts in, starts it and opens the place's page.</summary>
public partial class StartSessionSheet
{
    /// <summary>How many of the gyms somebody climbed in are offered; the others are behind "All gyms".</summary>
    internal const int GymsShown = 5;

    private const string Changed = "Your session changed in the meantime, so nothing was started.";
    private const string NotStarted = "The session was not started. Please try again.";

    // One for each gym, kept while the sheet is open: a start whose answer was lost is not made twice.
    private readonly Dictionary<Guid, Guid> keys = [];
    private IReadOnlyList<Wall>? walls;
    private IReadOnlyList<GymView> gyms = [];

    // The session a start in a gym may end: the one that was known when the sheet opened, or that it has named since.
    private Guid? shown;
    private bool starting;
    private string? error;

    /// <summary>The sheet was closed without a start.</summary>
    [Parameter]
    public EventCallback OnClose { get; set; }

    /// <summary>Somebody on no wall wants to log by grade instead.</summary>
    [Parameter]
    public EventCallback OnByGrade { get; set; }

    [Inject]
    private IWallService Walls { get; set; } = null!;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private IKioskContext KioskContext { get; set; } = null!;

    [Inject]
    private SessionState SessionState { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<StartSessionSheet> Logger { get; set; } = null!;

    /// <summary>Starts on the wall and opens it.</summary>
    internal Task StartOnWallAsync(Guid wallId) => StartAsync($"/walls/{wallId}?view=boulders", async () =>
    {
        await SessionState.StartAsync(wallId);
        return true;
    });

    /// <summary>Starts in the gym and opens its page, unless another session was begun since the sheet opened.</summary>
    internal Task StartInGymAsync(Guid gymId)
    {
        if (!keys.TryGetValue(gymId, out var key))
        {
            keys[gymId] = key = Guid.NewGuid();
        }

        return StartAsync($"/gyms/{gymId}", () => SessionState.StartInGymAsync(gymId, shown, key));
    }

    /// <summary>Closes the sheet, but not while a start is on its way: it would go on behind a sheet that looks cancelled.</summary>
    internal Task CloseAsync() => starting ? Task.CompletedTask : OnClose.InvokeAsync();

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync()
    {
        shown = SessionState.Current?.Id;
        var mine = await Walls.GetMyWallsAsync();

        // A wall tablet shows its one wall only: where its climber was elsewhere is not read there.
        if (!KioskContext.IsKiosk)
        {
            gyms = await ClimbedInAsync();
        }

        walls = mine;
    }

    // The walls can be picked without them.
    private async Task<IReadOnlyList<GymView>> ClimbedInAsync()
    {
        try
        {
            return await Gyms.ClimbedInAsync(GymsShown);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read the gyms somebody climbed in");
            return [];
        }
    }

    private async Task StartAsync(string page, Func<Task<bool>> start)
    {
        if (starting)
        {
            return;
        }

        (starting, error) = (true, null);
        try
        {
            if (await start())
            {
                // Still starting: the page is on its way, and another tap would end the new session.
                Navigation.NavigateTo(page);
                return;
            }

            (shown, error) = (SessionState.Current?.Id, Changed);
        }
        catch (UserFacingException ex)
        {
            // A past session is still being logged: the refusal says what to do.
            error = ex.Message;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not start a session for {Page}", page);
            error = NotStarted;
        }

        starting = false;
    }
}
