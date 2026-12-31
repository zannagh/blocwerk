// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>A wall's own switch, on its runner panel (wall admins; the save checks again).</summary>
public partial class WallOwnRunnersOnly
{
    private OwnRunnersOnlyStatus? status;

    /// <summary>Gets or sets the wall.</summary>
    [Parameter]
    [EditorRequired]
    public Guid WallId { get; set; }

    /// <summary>Gets or sets who is told whether the switch covers the wall, its own or its gym's.</summary>
    [Parameter]
    public EventCallback<bool> Changed { get; set; }

    [Inject]
    private GpuJobQueue Queue { get; set; } = null!;

    [Inject]
    private IWallService Walls { get; set; } = null!;

    [Inject]
    private ILogger<WallOwnRunnersOnly> Logger { get; set; } = null!;

    /// <inheritdoc/>
    protected override Task OnInitializedAsync() => ReadAsync();

    private async Task ReadAsync()
    {
        status = await Queue.OwnRunnersStatusAsync(WallId, CancellationToken.None);
        await Changed.InvokeAsync(status is { Applies: true });
    }

    private Task<bool> HasHoldsAsync() => Queue.HasLiveHoldsAsync(WallId, CancellationToken.None);

    // With the gym's switch on, switching the wall's off sends nothing anywhere.
    private async Task<bool> WaitingAsync() =>
        await Queue.OwnRunnersStatusAsync(WallId, CancellationToken.None) is { ByGym: false, Waiting: true };

    private async Task<string?> SaveAsync(bool on)
    {
        try
        {
            await Walls.UpdateSettingsAsync(WallId, new WallSettingsUpdate(OnlyOwnRunners: on));
            await ReadAsync();
            return null;
        }
        catch (Exception ex)
        {
            return ActionErrorText.Describe(ex, Logger, "The setting was not saved", wallId: WallId);
        }
    }
}
