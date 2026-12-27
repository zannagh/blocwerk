// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <content>
/// "Tick climbs" on an activity with a length and nothing ticked: the day and length come from the activity (Apple Health's
/// times first, then its timed or typed ones), and the question is where. The session opened overlaps the activity, so
/// the server links it to that same activity: its ticks join it and no second activity appears.
/// </content>
public partial class PastSessionPage
{
    // A few minutes in Apple Health still make a session one can tick in.
    private const int ShortestFromActivity = 10;

    // The activity the session is for, while its start still has to be put into the field.
    private ActivityDetail? fromActivity;

    /// <summary>The activity "Tick climbs" was tapped on.</summary>
    [SupplyParameterFromQuery(Name = "activity")]
    public Guid? Activity { get; set; }

    [Inject]
    private IProgressionService Progression { get; set; } = null!;

    /// <summary>The way here from an activity.</summary>
    internal static string ActivityHref(Guid activityId) => $"/session/past?activity={activityId}";

    /// <summary>
    /// Whether an activity offers "Tick climbs": it has nothing but a length, typed or from Apple Health. Not one with a
    /// tick, nor a hangboard or pull-up workout, whose day the joined session would lock.
    /// </summary>
    internal static bool OffersTicks(ActivityDetail activity) =>
        activity.DurationMinutes > 0 && activity.Boulders.Count == 0 && activity.Hangboard.Count == 0 && activity.Pullups.Count == 0;

    // An activity that is gone, not the reader's, or ticked meanwhile asks the usual questions.
    private async Task ReadActivityAsync()
    {
        if (Activity is not { } id || await Progression.GetActivityAsync(id) is not { } activity || !OffersTicks(activity))
        {
            return;
        }

        minutes = Math.Clamp(activity.DurationMinutes, ShortestFromActivity, SessionService.LongestPastMinutes);
        custom = minutes is not (60 or 90 or 120 or 180);
        startPicked = true;
        if (activity.PickedStart is null && !activity.HasStartTime)
        {
            // Only its day is known: no start is made up, the climber says when; the length stays.
            start = null;
            step = PastStep.When;
            return;
        }

        step = PastStep.Where;

        // A picked clock time is the climber's own already; an instant is put into the browser's clock after the first render.
        start = activity.PickedStart is { } picked
            ? $"{activity.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}T{picked.ToString("HH:mm", CultureInfo.InvariantCulture)}"
            : null;
        fromActivity = start is null ? activity : null;
    }

    private async Task FillStartFromActivityAsync()
    {
        if (fromActivity is not { } activity)
        {
            return;
        }

        fromActivity = null;
        try
        {
            start = await Js.InvokeAsync<string?>("bwTime.localInputOf", activity.StartedAt.UtcDateTime.ToString("o", CultureInfo.InvariantCulture));
        }
        catch (JSException)
        {
            // Back on the first step: the start is typed in by hand.
            step = PastStep.When;
        }

        if (string.IsNullOrEmpty(start))
        {
            step = PastStep.When;
        }
    }
}
