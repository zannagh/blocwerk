// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Core.Gyms;

/// <summary>A boulder that hung in a gym on the asked day.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="Name">Its name.</param>
/// <param name="Grade">Its grade, or null.</param>
/// <param name="HoldColor">The key of its colour, or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Place">Its place on the gym's map as it was tapped, or null.</param>
/// <param name="IsGone">Whether it has been archived since.</param>
/// <param name="Logged">The reader's own best result on it on that day, or null.</param>
/// <param name="Level">Its level while the gym's own grades are on, else null.</param>
public sealed record GymDayBoulder(
    Guid Id, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, SectionBoulderPlace? Place, bool IsGone,
    [property: JsonIgnore] AttemptType? Logged = null, [property: JsonIgnore] BoulderLevel? Level = null)
{
    // Text: the nullable enum would change AttemptType in the API document.
    /// <summary>The caller's own best result on it that day, Attempt, Send or Flash; null when they logged nothing.</summary>
    public string? LoggedThatDay => Logged?.ToString();
}
