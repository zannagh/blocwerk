// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The switch that lets climbers add boulders to a gym's sections and mark any as gone.</summary>
public partial class GymClimbersSwitch
{
    private Guid shown;
    private bool allowed;
    private bool busy;
    private int tries;

    // In the finished HTML a tap would reach nobody: off until the page is live.
    private bool Off => busy || !RendererInfo.IsInteractive;

    /// <summary>Gets or sets the gym as it was read.</summary>
    [Parameter]
    [EditorRequired]
    public GymView Gym { get; set; } = null!;

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private ILogger<GymClimbersSwitch> Logger { get; set; } = null!;

    /// <summary>Saves the switch.</summary>
    /// <param name="on">Whether climbers may.</param>
    /// <returns>A task that completes when it is saved or refused.</returns>
    internal async Task SetAsync(bool on)
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            await Gyms.SetClimbersAddBouldersAsync(Gym.Id, on);
            allowed = on;
        }
        catch (Exception ex)
        {
            Error = ActionErrorText.Describe(ex, Logger, "The setting was not saved", wallId: null);
        }
        finally
        {
            tries++;
            busy = false;
        }
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (shown != Gym.Id)
        {
            (shown, allowed) = (Gym.Id, Gym.ClimbersAddBoulders);
        }
    }
}
