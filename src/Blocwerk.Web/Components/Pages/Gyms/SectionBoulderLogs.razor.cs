// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The reader's own logs of a boulder in a gym's section. <see cref="IAttemptService"/> gives nobody else's there; a barred
/// person still deletes their own.
/// </summary>
public partial class SectionBoulderLogs
{
    private IReadOnlyList<Attempt> logged = [];
    private LogMover? mover;
    private Guid shown;
    private bool busy;
    private string? error;

    /// <summary>Gets or sets the boulder.</summary>
    [Parameter]
    [EditorRequired]
    public Guid BoulderId { get; set; }

    /// <summary>Gets or sets what happens after a log was deleted.</summary>
    [Parameter]
    public EventCallback OnDeleted { get; set; }

    /// <summary>Gets the logs shown.</summary>
    internal IReadOnlyList<Attempt> Listed => logged;

    [Inject]
    private IAttemptService Attempts { get; set; } = null!;

    [Inject]
    private ILogger<SectionBoulderLogs> Logger { get; set; } = null!;

    /// <summary>Reads the logs again: after one was added.</summary>
    /// <returns>A task that completes when they are shown.</returns>
    public async Task ReloadAsync()
    {
        try
        {
            logged = await Attempts.GetAttemptsForBoulderAsync(BoulderId);
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Describe(ex, Logger, "Your logs could not be read", wallId: null);
        }

        StateHasChanged();
    }

    /// <summary>Opens the sheet that moves one of the reader's logs to another day or time.</summary>
    /// <param name="log">The log.</param>
    /// <returns>A task that completes when the sheet is shown.</returns>
    internal Task ChangeAsync(Attempt log) => mover?.OpenAsync(new LogMoveTarget(
        log.Id, false, log.Type.ToString().ToLowerInvariant(), log.Timestamp, !PersonDay.IsTap(log.Timestamp, log.TimeIsWallClock))) ?? Task.CompletedTask;

    /// <summary>Deletes one of the reader's logs; a second tap while it is deleted does nothing.</summary>
    /// <param name="attemptId">The log.</param>
    /// <returns>A task that completes when the list shows it.</returns>
    internal async Task DeleteAsync(Guid attemptId)
    {
        if (busy)
        {
            return;
        }

        (busy, error) = (true, null);
        try
        {
            await Attempts.DeleteAttemptAsync(attemptId);
            await OnDeleted.InvokeAsync();
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Describe(ex, Logger, "The log was not deleted", wallId: null, ActionErrorText.TryAgain);
        }

        busy = false;
        await ReloadAsync();
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        if (shown != BoulderId)
        {
            (shown, logged, error) = (BoulderId, [], null);
            await ReloadAsync();
        }
    }
}
