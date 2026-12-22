// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>A session that is over: when it started and how long it lasted, then its climbs by grade.</summary>
public partial class PastSessionPage
{
    private static readonly (string Text, int Minutes)[] Lengths = [("1 h", 60), ("1.5 h", 90), ("2 h", 120), ("3 h", 180)];

    private readonly List<GymAscent> climbs = [];
    private ClimbingSession? session;
    private string? start;
    private bool startPicked;

    // The same times sent again keep their key, so a retry answers the session the first try added; other times are another session.
    private (string? Start, int Minutes, Guid Key)? sent;
    private int minutes = 90;
    private bool custom;
    private bool adding;
    private bool font = true;
    private string? error;

    [Inject]
    private ISessionService Sessions { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private IJSRuntime Js { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    protected override async Task OnInitializedAsync() => font = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await FillStartAsync();
            StateHasChanged();
        }
    }

    // Until somebody picks a start, the session ended just now, whatever its length.
    private async Task FillStartAsync()
    {
        if (startPicked || minutes is < 1 or > SessionService.LongestPastMinutes)
        {
            return;
        }

        try
        {
            start = await Js.InvokeAsync<string>("bwTime.localInput", minutes);
        }
        catch (JSException)
        {
            // The field stays as it is and is filled in by hand.
        }
    }

    private void PickStart(ChangeEventArgs e)
    {
        start = e.Value?.ToString();
        startPicked = true;
    }

    private bool IsPicked(int length) => !custom && minutes == length;

    private Task PickLength(int length)
    {
        custom = false;
        minutes = length;
        return FillStartAsync();
    }

    private Guid KeyOfThisTry()
    {
        var key = sent is { } last && last.Start == start && last.Minutes == minutes ? last.Key : Guid.NewGuid();
        sent = (start, minutes, key);
        return key;
    }

    private void SetScale(bool preferFont) => font = preferFont;

    private async Task AddAsync()
    {
        if (adding || session is not null)
        {
            return;
        }

        adding = true;
        error = null;
        try
        {
            // The browser knows its own zone, also what it was on that day; the server never guesses it.
            var instant = await Js.InvokeAsync<string?>("bwTime.toInstant", start);
            if (!DateTimeOffset.TryParse(instant, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var from))
            {
                error = "Please pick the day and time you started.";
                return;
            }

            session = await Sessions.AddPastSessionAsync(null, from, minutes, KeyOfThisTry());
        }
        catch (UserFacingException ex)
        {
            error = ex.Message == SessionService.PastLengthMessage ? "A session lasts between 10 minutes and 12 hours." : "This session would end in the future. Please check the start and the length.";
        }
        catch (Exception)
        {
            error = "The session was not added. Please try again.";
        }
        finally
        {
            adding = false;
        }
    }

    private void Add(GymAscent climb) => climbs.Add(climb);

    private void Remove(GymAscent climb) => climbs.RemoveAll(c => c.Id == climb.Id);

    private void Done() => Navigation.NavigateTo(session?.ActivityId is { } activityId ? $"/activity/{activityId}" : "/activity");
}
