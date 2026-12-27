// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.Sessions;

namespace Blocwerk.Web.Controllers;

/// <summary>The answer to changing the day, start or length of a past session.</summary>
/// <param name="Session">The session as it is now, with its place.</param>
/// <param name="From">Its start and length before.</param>
/// <param name="Held">How many climbs fell after the new end and now sit at it.</param>
/// <param name="CanUndo">Whether sending <paramref name="From"/> back puts everything back exactly: only when none was held.</param>
/// <param name="Message">One or two sentences to show.</param>
public sealed record PastSessionTimeResponse(
    PlacedSessionResponse Session,
    PastSessionTimeFrom From,
    int Held,
    bool CanUndo,
    string Message)
{
    /// <summary>The answer for what the service did.</summary>
    /// <param name="changed">What changed.</param>
    /// <returns>The answer.</returns>
    public static PastSessionTimeResponse Of(PastSessionChanged changed) => new(
        changed.Session.ToPlacedResponse(),
        new PastSessionTimeFrom(changed.FromStart, changed.FromMinutes),
        changed.Held,
        changed.CanUndo,
        changed.Message);
}
