// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>The red dot's page: the past session being logged, what was ticked into it, and "Finish logging".</summary>
public partial class PastLoggingPage
{
    private List<BoulderAttemptSummary> ticked = [];
    private bool finishing;
    private bool changeable;
    private bool font = true;
    private string? error;

    // The grade pad is open: asked for, or a grade was tapped in the gym before the session was opened.
    private bool grading;

    /// <summary>A grade tapped in the gym before the session was opened, picked again in the grade pad.</summary>
    [SupplyParameterFromQuery(Name = "grade")]
    public string? StartWith { get; set; }

    [Inject]
    private SessionState SessionState { get; set; } = null!;

    [Inject]
    private IProgressionService Progression { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    public void Dispose() => SessionState.Changed -= OnChanged;

    protected override async Task OnInitializedAsync()
    {
        SessionState.Changed += OnChanged;
        await SessionState.RefreshAsync();
        font = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
        grading = !string.IsNullOrEmpty(StartWith);
        await ReadAsync();
    }

    private static string? Place(ClimbingSession past) => past.GymName ?? past.Wall?.Name;

    private static string? PlaceHref(ClimbingSession past) =>
        past.GymId is { } gymId ? $"/gyms/{gymId}" : past.WallId is { } wallId ? $"/walls/{wallId}?view=boulders" : null;

    private static int Minutes(ClimbingSession past) => (int)Math.Round(((past.EndedAt ?? past.StartedAt) - past.StartedAt).TotalMinutes);

    private string Grade(BoulderAttemptSummary boulder) =>
        boulder.Level ?? (boulder.Grade is { Length: > 0 } grade ? GradeScale.Display(grade, font) : "No grade");

    private void OnChanged() => _ = InvokeAsync(StateHasChanged);

    private async Task ReadAsync()
    {
        var activity = SessionState.Logging?.ActivityId is { } activityId ? await Progression.GetActivityAsync(activityId) : null;
        ticked = activity?.Boulders ?? [];

        // The server refuses a session whose entry has its times from Apple Health: the page does not offer it there.
        changeable = SessionState.Logging is { AddedAfterwards: true } && activity is { TimeSource: not ActivityTimeSource.Health };
    }

    private async Task ChangedAsync()
    {
        await SessionState.RefreshAsync();
        await ReadAsync();
    }

    private async Task FinishAsync()
    {
        if (finishing)
        {
            return;
        }

        finishing = true;
        error = null;
        try
        {
            var activityId = await SessionState.FinishLoggingAsync();
            Navigation.NavigateTo(activityId is { } id ? $"/activity/{id}" : "/activity");
        }
        catch (Exception)
        {
            error = "Logging was not finished. Please try again.";
            finishing = false;
        }
    }
}
