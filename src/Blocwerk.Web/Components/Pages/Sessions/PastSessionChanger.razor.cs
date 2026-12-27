// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>
/// Moves a session added afterwards to a picked start and length, with its climbs; shows the server's sentence, and Undo
/// only when the server says it puts everything back (no climb was held at a shorter end).
/// </summary>
public partial class PastSessionChanger
{
    /// <summary>The answer after Undo.</summary>
    public const string MovedBack = "Moved back.";

    /// <summary>The refusal of a session that is gone, or not the reader's any more.</summary>
    public const string GoneMessage = "This session is not there any more.";

    /// <summary>The sentence for an unexpected failure.</summary>
    public const string FailedMessage = "The session was not changed. Please try again.";

    private const string PickFormat = "yyyy-MM-ddTHH:mm";
    private static readonly int[] Lengths = [60, 90, 120, 180];

    private bool open;
    private string? start;
    private int minutes;
    private bool custom;
    private bool busy;
    private bool focusPending;
    private ElementReference sheet;
    private string? error;
    private string? answer;
    private (DateTimeOffset Start, int Minutes)? undo;

    /// <summary>Gets or sets the session being logged.</summary>
    [Parameter]
    [EditorRequired]
    public ClimbingSession Session { get; set; } = null!;

    /// <summary>Gets or sets what happens after the session moved, also back by Undo: the page reads it again.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Gets a value indicating whether the picker is open.</summary>
    internal bool IsOpen => open;

    /// <summary>Gets the sentence shown after a change.</summary>
    internal string? Answer => answer;

    /// <summary>Gets a value indicating whether Undo is offered.</summary>
    internal bool CanUndo => undo is not null;

    /// <summary>Gets the refusal shown in the picker.</summary>
    internal string? Error => error;

    [Inject]
    private IPastSessionChangeService Changes { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private IJSRuntime Js { get; set; } = null!;

    [Inject]
    private ILogger<PastSessionChanger> Logger { get; set; } = null!;

    /// <summary>Opens the picker at the session's start and length, as the reader's clock shows them.</summary>
    /// <returns>A task that completes when the picker is filled.</returns>
    internal async Task OpenAsync()
    {
        var end = Session.EndedAt ?? Session.StartedAt;
        minutes = (int)Math.Round((end - Session.StartedAt).TotalMinutes);
        custom = !Lengths.Contains(minutes);
        start = await ClockOfAsync(Session.StartedAt);
        (open, error, answer, undo, focusPending) = (true, null, null, null, true);
    }

    /// <summary>Takes a picked start, as the field holds it.</summary>
    /// <param name="text">The field's value, e.g. 2026-12-18T10:00.</param>
    internal void Pick(string? text) => start = text;

    /// <summary>Takes a length.</summary>
    /// <param name="length">The minutes.</param>
    internal void PickLength(int length) => (custom, minutes) = (false, length);

    /// <summary>Moves the session to the picked start and length.</summary>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task ChangeAsync()
    {
        if (busy || await StartAsync() is not { } from)
        {
            return;
        }

        if (await TryChangeAsync(from, minutes) is { } changed)
        {
            (open, answer) = (false, changed.Message);
            undo = changed.CanUndo ? (changed.FromStart, changed.FromMinutes) : null;
        }
    }

    /// <summary>Moves the session back to its start and length before the change.</summary>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task UndoAsync()
    {
        if (busy || undo is not { } back)
        {
            return;
        }

        if (await TryChangeAsync(back.Start, back.Minutes) is not null)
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
        // A keyboard or a screen reader lands on the picker, which names itself, not back at the top of the page.
        if (focusPending && open)
        {
            focusPending = false;
            try
            {
                await sheet.FocusAsync();
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException)
            {
                // No browser behind the circuit (a prerender, a test): nothing to focus.
            }
        }
    }

    private void PickStart(ChangeEventArgs e) => Pick(e.Value?.ToString());

    private void Close() => (open, error) = (false, null);

    private void Dismiss() => (answer, undo) = (null, null);

    // The browser's clock at that instant; the profile's zone where no browser answers.
    private async Task<string> ClockOfAsync(DateTimeOffset at)
    {
        try
        {
            if (await Js.InvokeAsync<string?>("bwTime.localInputOf", at.ToString("O", CultureInfo.InvariantCulture)) is { Length: > 0 } local)
            {
                return local;
            }
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
            // No browser behind the circuit (a prerender, a test): the profile's zone below.
        }

        var zone = PersonDay.Zone((await CurrentUser.GetCurrentUserAsync()).TimeZoneId);
        return TimeZoneInfo.ConvertTime(at, zone).DateTime.ToString(PickFormat, CultureInfo.InvariantCulture);
    }

    // The picked start with the browser's offset on that day, as a new past session is sent; null when none is picked.
    private async Task<DateTimeOffset?> StartAsync()
    {
        if (!DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
        {
            error = "Please pick the day and time you started.";
            return null;
        }

        try
        {
            var instant = await Js.InvokeAsync<string?>("bwTime.toInstant", start);
            if (DateTimeOffset.TryParse(instant, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var from))
            {
                return new DateTimeOffset(clock, TimeSpan.FromMinutes(Math.Round((clock - from.UtcDateTime).TotalMinutes)));
            }
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
            // No browser: the profile's zone below.
        }

        var zone = PersonDay.Zone((await CurrentUser.GetCurrentUserAsync()).TimeZoneId);
        return new DateTimeOffset(clock, zone.GetUtcOffset(DateTime.SpecifyKind(clock, DateTimeKind.Unspecified)));
    }

    private async Task<PastSessionChanged?> TryChangeAsync(DateTimeOffset from, int length)
    {
        (busy, error) = (true, null);
        PastSessionChanged? changed = null;
        try
        {
            changed = await Changes.ChangeAsync(Session.Id, from, length);
            error = changed is null ? GoneMessage : null;
        }
        catch (Exception ex)
        {
            error = Refusal(ex);
        }

        busy = false;
        if (changed is not null)
        {
            await OnChanged.InvokeAsync();
        }

        return changed;
    }

    // What the server says, as it says it; only the unexpected is logged and told in a sentence of its own.
    private string Refusal(Exception ex) => ex switch
    {
        UserFacingException refused => PastRefusal.Words(refused.Message),
        PastSessionSectionClosedException or PastSessionConflictException => ex.Message,
        InvalidOperationException { Message: GymClimberAccess.NotNow } => ex.Message,
        _ => ActionErrorText.Sentence(ex, Logger, FailedMessage),
    };
}
