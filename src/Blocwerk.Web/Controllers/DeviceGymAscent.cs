// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Controllers;

/// <summary>A climb logged by grade, in a gym or in none, as the companion app reads its own.</summary>
/// <param name="Id">The climb.</param>
/// <param name="GymId">The gym it was logged in; null for one logged without a gym and once the gym was deleted.</param>
/// <param name="Grade">The grade as a Font label; the app shows it in the scale of the profile, like a boulder's.</param>
/// <param name="Type">Attempt, Send or Flash.</param>
/// <param name="LoggedAt">When it was climbed.</param>
/// <param name="ClientRequestId">The replay key it was sent with, if any.</param>
/// <param name="ActivityId">The history entry it belongs to.</param>
/// <param name="WithoutGym">Logged in no gym at all; false for a climb whose gym was deleted.</param>
public sealed record DeviceGymAscent(
    Guid Id, Guid? GymId, string Grade, string Type, DateTimeOffset LoggedAt, Guid? ClientRequestId, Guid? ActivityId, bool WithoutGym = false)
{
    /// <summary>The app's shape of <paramref name="ascent"/>.</summary>
    public static DeviceGymAscent From(GymAscent ascent) => new(
        ascent.Id, ascent.GymId, ascent.Grade, ascent.Type.ToString(), ascent.LoggedAt, ascent.ClientRequestId, ascent.ActivityId, ascent.WithoutGym);
}
