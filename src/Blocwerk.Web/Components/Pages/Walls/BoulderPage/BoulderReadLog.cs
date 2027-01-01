// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls.BoulderPage;

internal static class BoulderReadLog
{
    // A share link's viewer who is not signed in is refused the panels on every view: that is no failure.
    public static void LogFailedRead(this ILogger logger, Exception ex, string what, IBoulderPageRoute route) => logger.Log(
        ex is UnauthorizedAccessException ? LogLevel.Debug : LogLevel.Warning,
        ex,
        "Could not read the {What} of boulder {BoulderId} on wall {WallId}",
        what,
        route.BoulderId,
        route.WallId);
}
