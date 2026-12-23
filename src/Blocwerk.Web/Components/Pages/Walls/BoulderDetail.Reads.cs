// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>The log line of a read this page can do without.</summary>
public partial class BoulderDetail
{
    // A share link's viewer who is not signed in is refused the panels on every view: that is no failure.
    private void LogFailedRead(Exception ex, string what) => Logger.Log(
        ex is UnauthorizedAccessException ? LogLevel.Debug : LogLevel.Warning,
        ex,
        "Could not read the {What} of boulder {BoulderId} on wall {WallId}",
        what,
        BoulderId,
        WallId);
}
