// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The reader's own climbs in one gym. <see cref="IGymAscentService"/> reads and deletes the caller's rows only, so
/// nothing here names anybody else.
/// </summary>
public partial class GymClimbs
{
    private const int FirstShown = 5;

    private IReadOnlyList<GymAscent>? climbs;
    private LogMover? mover;
    private int? shown;
    private bool all;
    private bool busy;
    private string? error;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets a value indicating whether grades are shown on the Font scale, else on the V scale.</summary>
    [Parameter]
    public bool PreferFont { get; set; } = true;

    /// <summary>Gets or sets a number that changes when the climbs changed elsewhere on the page: the list is read again.</summary>
    [Parameter]
    public int Version { get; set; }

    /// <summary>Gets the climbs shown: the newest few, so the gym's walls below stay near, or all that were read.</summary>
    internal IReadOnlyList<GymAscent> Listed => all ? climbs ?? [] : (climbs ?? []).Take(FirstShown).ToList();

    [Inject]
    private IGymAscentService Ascents { get; set; } = null!;

    [Inject]
    private ILogger<GymClimbs> Logger { get; set; } = null!;

    /// <summary>Shows every climb that was read.</summary>
    internal void ShowAll() => all = true;

    /// <summary>Deletes one of the reader's climbs here; a second tap while it is deleted does nothing.</summary>
    internal async Task DeleteAsync(Guid climbId)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        var deleted = await TryAsync(() => Ascents.DeleteMineAsync(GymId, climbId), "The climb was not deleted. Please try again.");
        busy = false;
        if (deleted)
        {
            await ReadAsync();
        }
    }

    /// <summary>Opens the sheet that moves one of the reader's climbs to another day or time.</summary>
    /// <param name="climb">The climb.</param>
    /// <param name="grade">Its grade as shown.</param>
    /// <returns>A task that completes when the sheet is shown.</returns>
    internal Task ChangeAsync(GymAscent climb, string grade) =>
        mover?.OpenAsync(new LogMoveTarget(climb.Id, true, $"{grade} climb", climb.LoggedAt, false)) ?? Task.CompletedTask;

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        if (shown != Version)
        {
            shown = Version;
            await ReadAsync();
        }
    }

    private Task ReadAsync() => TryAsync(
        async () => climbs = (await Ascents.ListMineAsync(GymId, 0, 20)).Ascents,
        "Your climbs here could not be loaded. Reload the page to see them.");

    // A refusal is said in the service's words, anything else in ours.
    private async Task<bool> TryAsync(Func<Task> work, string failed)
    {
        error = null;
        try
        {
            await work();
            return true;
        }
        catch (Exception ex) when (ex is UserFacingException or KioskRestrictedException)
        {
            error = ex.Message;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The climbs by grade in gym {GymId} could not be read or changed", GymId);
            error = failed;
        }

        return false;
    }
}
