// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>
/// A session that is over: when it started and how long it lasted, then where. In a gym or on a home wall it stays open
/// for logging (the red dot) and the climber ticks boulders there; "Grades only" adds it at once and asks for grades.
/// </summary>
public partial class PastSessionPage : IDisposable
{
    private readonly List<GymAscent> climbs = [];
    private List<Wall> walls = [];
    private ClimbingSession? session;
    private GymView? gym;
    private bool gymMissing;
    private string? start;
    private bool startPicked;
    private PastStep step = PastStep.When;

    // The same times sent again keep their key, so a retry answers the session the first try added; other times are another session.
    private (string? Start, int Minutes, Guid Key)? sent;
    private int minutes = 90;
    private bool custom;
    private bool adding;
    private bool font = true;
    private string? error;

    /// <summary>The gym it was in, from the gym page's own link: the question where is skipped.</summary>
    [SupplyParameterFromQuery(Name = "gym")]
    public string? Gym { get; set; }

    /// <summary>The grade that was tapped in the gym, picked again once climbs can be added.</summary>
    [SupplyParameterFromQuery(Name = "grade")]
    public string? Grade { get; set; }

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private IWallService Walls { get; set; } = null!;

    [Inject]
    private ISessionService Sessions { get; set; } = null!;

    [Inject]
    private SessionState SessionState { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private IJSRuntime Js { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    // The address names a gym that is not read yet, or is not there: added now, the session would be in no place.
    private bool AwaitsGym => !string.IsNullOrEmpty(Gym) && gym is null;

    // The start as typed on the climber's own clock, above the question where.
    private string WhenShown =>
        DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock)
            ? $"{clock.ToString("dddd d MMMM, HH:mm", CultureInfo.InvariantCulture)} for {PastLength.Words(minutes)}"
            : "";

    /// <summary>The way here from a gym, with the grade that was tapped there.</summary>
    internal static string Href(Guid gymId, string? grade) =>
        $"/session/past?gym={gymId}{(grade is null ? null : $"&grade={Uri.EscapeDataString(grade)}")}";

    public void Dispose() => SessionState.Changed -= OnChanged;

    protected override async Task OnInitializedAsync()
    {
        SessionState.Changed += OnChanged;
        await SessionState.EnsureLoadedAsync();
        font = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
        await ReadActivityAsync();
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

        // The activity is read after the first render has already happened: its start comes with a later one.
        if (fromActivity is not null)
        {
            await FillStartFromActivityAsync();
            StateHasChanged();
        }
    }

    private void OnChanged() => _ = InvokeAsync(StateHasChanged);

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

    private Task PickLength(int length)
    {
        custom = false;
        minutes = length;
        return FillStartAsync();
    }

    private Task SetMinutesAsync(int typed)
    {
        minutes = typed;
        return FillStartAsync();
    }

    private Guid KeyOfThisTry()
    {
        var key = sent is { } last && last.Start == start && last.Minutes == minutes ? last.Key : Guid.NewGuid();
        sent = (start, minutes, key);
        return key;
    }

    private void SetScale(bool preferFont) => font = preferFont;

    private void Back()
    {
        error = null;
        step = step is PastStep.PickGym or PastStep.PickWall ? PastStep.Where : PastStep.When;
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
