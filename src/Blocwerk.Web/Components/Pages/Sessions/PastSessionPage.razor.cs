// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>A session that is over, in a gym or in no place: when it started, how long it lasted and its boulders, then its climbs by grade.</summary>
public partial class PastSessionPage
{
    private static readonly (string Text, int Minutes)[] Lengths = [("1 h", 60), ("1.5 h", 90), ("2 h", 120), ("3 h", 180)];

    private readonly List<GymAscent> climbs = [];
    private readonly PastPicks picks = new();
    private ClimbingSession? session;
    private GymView? gym;
    private bool gymMissing;
    private string? start;
    private bool startPicked;

    // The same times sent again keep their key, so a retry answers the session the first try added; other times are another session.
    private (string? Start, int Minutes, string Picks, Guid Key)? sent;
    private int minutes = 90;
    private bool custom;
    private bool adding;
    private bool font = true;
    private string? error;

    /// <summary>The gym it was in; none for a session in no place.</summary>
    [SupplyParameterFromQuery(Name = "gym")]
    public string? Gym { get; set; }

    /// <summary>The grade that was tapped in the gym, picked again once climbs can be added.</summary>
    [SupplyParameterFromQuery(Name = "grade")]
    public string? Grade { get; set; }

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private ISessionService Sessions { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private IJSRuntime Js { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    // The day on the climber's own calendar: the date of the start as it is typed. A year still being typed
    // (0002) is none, or the picks would be dropped for it.
    private DateOnly? Day =>
        start is { Length: >= 10 } && DateOnly.TryParseExact(start[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            && day.Year >= SessionService.EarliestPast.Year
            ? day
            : null;

    // The address names a gym that is not read yet, or is not there: added now, the session would be in no place.
    private bool AwaitsGym => !string.IsNullOrEmpty(Gym) && gym is null;

    /// <summary>The way here from a gym, with the grade that was tapped there.</summary>
    internal static string Href(Guid gymId, string? grade) =>
        $"/session/past?gym={gymId}{(grade is null ? null : $"&grade={Uri.EscapeDataString(grade)}")}";

    protected override async Task OnInitializedAsync()
    {
        font = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
        if (string.IsNullOrEmpty(Gym))
        {
            return;
        }

        // A hidden gym takes no session, from the people who run it either. Never one in no place instead.
        gym = Guid.TryParse(Gym, out var id) && await Gyms.GetAsync(id) is { IsHidden: false } found ? found : null;
        gymMissing = gym is null;
    }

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
        var key = sent is { } last && last.Start == start && last.Minutes == minutes && last.Picks == picks.Fingerprint ? last.Key : Guid.NewGuid();
        sent = (start, minutes, picks.Fingerprint, key);
        return key;
    }

    private void SetScale(bool preferFont) => font = preferFont;

    private async Task AddAsync()
    {
        if (adding || AwaitsGym || session is not null)
        {
            return;
        }

        adding = true;
        error = null;
        try
        {
            // The browser knows its own zone, also what it was on that day; the server never guesses it.
            var instant = await Js.InvokeAsync<string?>("bwTime.toInstant", start);
            if (!DateTimeOffset.TryParse(instant, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var from)
                || !DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
            {
                error = "Please pick the day and time you started.";
                return;
            }

            // With the browser's offset: the day of the boulders is the day on the climber's own clock.
            var offset = TimeSpan.FromMinutes(Math.Round((clock - from.UtcDateTime).TotalMinutes));
            session = await Sessions.AddPastSessionAsync(gym?.Id, new DateTimeOffset(clock, offset), minutes, KeyOfThisTry(), picks.ForSave());
        }
        catch (UserFacingException ex)
        {
            error = Words(ex.Message);
        }
        catch (TermsNotAcceptedException ex)
        {
            error = ex.Message;
        }
        catch (InvalidOperationException ex) when (ex.Message == GymClimberAccess.NotNow)
        {
            error = ex.Message;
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

    private static string Words(string refusal) => refusal switch
    {
        SessionService.PastLengthMessage => "A session lasts between 10 minutes and 12 hours.",
        SessionService.PastEndMessage => "This session would end in the future. Please check the start and the length.",
        _ => refusal,
    };

    private void Add(GymAscent climb) => climbs.Add(climb);

    private void Remove(GymAscent climb) => climbs.RemoveAll(c => c.Id == climb.Id);

    private void Done() => Navigation.NavigateTo(session?.ActivityId is { } activityId ? $"/activity/{activityId}" : "/activity");
}
