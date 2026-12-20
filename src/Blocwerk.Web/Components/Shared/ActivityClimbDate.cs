// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The day a climb on a boulder's activity row happened, read from how <see cref="Attempt.Timestamp"/> was stored. A tap is
/// a real instant (the viewer's own day is its local date). A backdated log is the picked wall-clock time stored as if it
/// were UTC (<see cref="Backdated"/>), so its date is shown as stored and never shifted into the viewer's zone. No stored
/// flag tells them apart; the backdate form only ever writes whole minutes, a tap carries its seconds.
/// </summary>
internal static class ActivityClimbDate
{
    private static readonly TimeSpan LateTap = TimeSpan.FromHours(1);

    /// <summary>The wall-clock time the backdate form picked, stored whole minutes at offset zero.</summary>
    internal static DateTimeOffset Backdated(DateTime picked) =>
        new(DateTime.SpecifyKind(new DateTime(picked.Ticks - (picked.Ticks % TimeSpan.TicksPerMinute)), DateTimeKind.Unspecified), TimeSpan.Zero);

    /// <summary>
    /// The climb date to show beside the row, or null when the row's own time already says it: a tap logged when it
    /// happened. <c>WallClock</c> is true for a backdated log, whose date is not localized.
    /// </summary>
    internal static (DateTimeOffset Value, bool WallClock)? Of(ActivityLogEntry entry)
    {
        if (entry.Attempt is not { } attempt)
        {
            return null;
        }

        var wallClock = attempt.Timestamp.Ticks % TimeSpan.TicksPerMinute == 0;
        if (!wallClock && (entry.Timestamp - attempt.Timestamp).Duration() <= LateTap)
        {
            return null;
        }

        return (attempt.Timestamp, wallClock);
    }
}
