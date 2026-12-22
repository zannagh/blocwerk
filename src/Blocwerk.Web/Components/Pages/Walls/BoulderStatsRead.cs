// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// One live stats refresh of the boulder page (BoulderDetail.Feed.cs), read first and applied in one step, so nothing of
/// it lands when the page has moved on to another boulder meanwhile. A null part was not re-read.
/// </summary>
internal sealed class BoulderStatsRead
{
    public AttemptSummary? Summary { get; set; }

    public RatingInfo? Rating { get; set; }

    public bool? Favorite { get; set; }

    public bool? Project { get; set; }
}
