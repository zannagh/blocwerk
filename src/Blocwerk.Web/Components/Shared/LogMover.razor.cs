// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services.Activities;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Moves one of the reader's climbs to a picked day and time (a clock time in their profile's zone, as the server reads
/// it), then shows the server's sentence with Undo. Undo puts back exactly what was stored; a removed empty entry stays
/// removed, which the sentence says.
/// </summary>
public partial class LogMover
{
    /// <summary>The answer after Undo.</summary>
    public const string MovedBack = "Moved back.";

    /// <summary>The refusal of a climb that is gone or not the reader's any more.</summary>
    public const string GoneMessage = "This climb is not there any more.";

    private const string PickFormat = "yyyy-MM-ddTHH:mm";

    private readonly string uid = Guid.NewGuid().ToString("N")[..8];
    private LogMoveTarget? target;
    private DateTime? picked;
    private string? pickedText;
    private string? answer;
    private (Guid Id, bool IsAscent, LogTime From)? undo;
    private TimeZoneInfo zone = TimeZoneInfo.Utc;
    private bool busy;
    private bool focusPending;
    private ElementReference atInput;
    private string? error;

    /// <summary>Gets or sets what happens after a climb moved, also back by Undo: the list reads its climbs again.</summary>
    [Parameter]
    public EventCallback OnMoved { get; set; }

    /// <summary>Gets the climb being moved, if the sheet is open.</summary>
    internal LogMoveTarget? Target => target;

    /// <summary>Gets the sentence shown after a move.</summary>
    internal string? Answer => answer;

    /// <summary>Gets a value indicating whether Undo is offered.</summary>
    internal bool CanUndo => undo is not null;

    /// <summary>Gets the refusal shown in the sheet.</summary>
    internal string? Error => error;

    private string TitleId => $"log-move-title-{uid}";

    private string InputId => $"log-move-at-{uid}";

    private string Latest => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime.ToString(PickFormat, CultureInfo.InvariantCulture);

    // Resolved when a climb is opened or moved, not when the list is drawn: a page that shows climbs needs nothing more.
    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    private ILogMoveService Moves => Services.GetRequiredService<ILogMoveService>();

    [Inject]
    private ILogger<LogMover> Logger { get; set; } = null!;

    /// <summary>Opens the sheet for <paramref name="climb"/>, with its time as the reader's clock showed it.</summary>
    /// <param name="climb">The climb.</param>
    /// <returns>A task that completes when the sheet is shown.</returns>
    public async Task OpenAsync(LogMoveTarget climb)
    {
        zone = PersonDay.Zone((await Services.GetRequiredService<ICurrentUserService>().GetCurrentUserAsync()).TimeZoneId);
        var clock = climb.StoredIsWallClock ? climb.Stored.UtcDateTime : TimeZoneInfo.ConvertTime(climb.Stored, zone).DateTime;
        Pick(clock);
        (target, error, answer, undo, focusPending) = (climb, null, null, null, true);
        StateHasChanged();
    }

    /// <summary>Takes the picked day and time.</summary>
    /// <param name="text">The input's value, e.g. 2026-12-19T11:00.</param>
    internal void Pick(string? text) =>
        picked = DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? Pick(at) : null;

    /// <summary>Moves the climb to the picked time.</summary>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task MoveAsync()
    {
        if (busy || target is not { } climb || picked is not { } at)
        {
            return;
        }

        var to = new LogTime(new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Unspecified), TimeSpan.Zero), true);
        if (await TryMoveAsync(climb.Id, climb.IsAscent, to) is { } moved)
        {
            (target, answer, undo) = (null, moved.Message, (climb.Id, climb.IsAscent, moved.From));
        }
    }

    /// <summary>Moves the climb back to what was stored before.</summary>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task UndoAsync()
    {
        if (busy || undo is not { } back)
        {
            return;
        }

        if (await TryMoveAsync(back.Id, back.IsAscent, back.From) is not null)
        {
            (answer, undo) = (MovedBack, null);
        }
        else
        {
            answer = error;
        }
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // A keyboard or a screen reader lands on the picker, not back at the top of the list.
        if (focusPending && target is not null)
        {
            focusPending = false;
            try
            {
                await atInput.FocusAsync();
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException)
            {
                // No browser behind the circuit (a prerender, a test): nothing to focus.
            }
        }
    }

    private void OnPicked(ChangeEventArgs e) => Pick(e.Value as string);

    private DateTime Pick(DateTime at)
    {
        pickedText = at.ToString(PickFormat, CultureInfo.InvariantCulture);
        return at;
    }

    private void Close() => (target, error) = (null, null);

    private void Dismiss() => (answer, undo) = (null, null);

    private async Task<LogMoved?> TryMoveAsync(Guid id, bool isAscent, LogTime to)
    {
        (busy, error) = (true, null);
        LogMoved? moved = null;
        try
        {
            moved = isAscent ? await Moves.MoveAscentAsync(id, to) : await Moves.MoveAttemptAsync(id, to);
            error = moved is null ? GoneMessage : null;
        }
        catch (LogMoveConflictException ex)
        {
            error = ex.Message;
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Describe(ex, Logger, "The climb was not moved", wallId: null, ActionErrorText.TryAgain);
        }

        busy = false;
        if (moved is not null)
        {
            await OnMoved.InvokeAsync();
        }

        return moved;
    }
}
