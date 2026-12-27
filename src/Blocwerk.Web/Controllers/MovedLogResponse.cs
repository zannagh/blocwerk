// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.Activities;

namespace Blocwerk.Web.Controllers;

/// <summary>The answer to moving a climb to another time.</summary>
/// <param name="LogId">The climb.</param>
/// <param name="From">Its time before, as stored: Undo sends it back as <c>at</c>.</param>
/// <param name="FromIsWallClock">Whether <paramref name="From"/> is a picked clock time: Undo sends it as <c>timeIsWallClock</c>.</param>
/// <param name="To">Its time now, as stored.</param>
/// <param name="ToIsWallClock">Whether <paramref name="To"/> is a picked clock time.</param>
/// <param name="ActivityId">The history entry it is in now.</param>
/// <param name="SessionId">The session it joined, if it fell into one.</param>
/// <param name="OldRemoved">Whether the entry it left was empty and removed; Undo does not bring that one back.</param>
/// <param name="Message">One or two sentences to show.</param>
public sealed record MovedLogResponse(
    Guid LogId,
    DateTimeOffset From,
    bool FromIsWallClock,
    DateTimeOffset To,
    bool ToIsWallClock,
    Guid ActivityId,
    Guid? SessionId,
    bool OldRemoved,
    string Message)
{
    /// <summary>The answer for what the service did.</summary>
    /// <param name="moved">What moved.</param>
    /// <returns>The answer.</returns>
    public static MovedLogResponse Of(LogMoved moved) => new(
        moved.LogId,
        moved.From.Stored,
        moved.From.IsWallClock,
        moved.To.Stored,
        moved.To.IsWallClock,
        moved.ActivityId,
        moved.SessionId,
        moved.OldRemoved,
        moved.Message);
}
