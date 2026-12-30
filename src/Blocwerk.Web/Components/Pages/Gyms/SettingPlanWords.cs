// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>How the pages say a setting plan.</summary>
internal static class SettingPlanWords
{
    /// <summary>The one line with the day alone: "New boulders on 14 January".</summary>
    public static string NewOn(DateOnly day) => $"New boulders on {day.ToString("d MMMM", CultureInfo.InvariantCulture)}";

    /// <summary>"Sat 26 Dec".</summary>
    public static string Day(DateOnly day) => day.ToString("ddd d MMM", CultureInfo.InvariantCulture);

    /// <summary>"6 pm", "6:30 pm".</summary>
    public static string Clock(TimeOnly time) =>
        time.ToString(time.Minute == 0 ? "h tt" : "h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant();

    /// <summary>"new boulders usually from 6 pm".</summary>
    public static string From(TimeOnly finishBy) => $"new boulders usually from {Clock(finishBy)}";
}
