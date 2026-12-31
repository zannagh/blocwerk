// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The gym's own runners: listing them and creating one, whose key is shown exactly once.</summary>
public partial class GymRunners
{
    private IReadOnlyList<GpuRunnerInfo>? runners;
    private GpuRunnerCreated? created;
    private string name = string.Empty;
    private string? error;
    private bool busy;
    private Guid loadedFor;

    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    [Inject]
    private IGpuRunnerService Runners { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        if (loadedFor == GymId)
        {
            return;
        }

        (loadedFor, created, error) = (GymId, null, null);
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        try
        {
            runners = await Runners.ListForGymAsync(GymId);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or UserFacingException or KioskRestrictedException)
        {
            error = ex.Message;
        }
    }

    private async Task TakeOffAsync(Guid runnerId)
    {
        (busy, error) = (true, null);
        try
        {
            await Runners.RemoveFromGymAsync(GymId, runnerId);
            await ReloadAsync();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or UserFacingException or KioskRestrictedException)
        {
            error = ex.Message;
        }
        finally
        {
            busy = false;
        }
    }

    private async Task CreateAsync()
    {
        (busy, error) = (true, null);
        try
        {
            created = await Runners.CreateForGymAsync(GymId, name);
            name = string.Empty;
            await ReloadAsync();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or UserFacingException or KioskRestrictedException)
        {
            error = ex.Message;
        }
        finally
        {
            busy = false;
        }
    }
}
