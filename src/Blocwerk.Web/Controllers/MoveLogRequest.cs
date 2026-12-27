// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Body of <c>PUT /api/v1/me/attempts/{id}/time</c> and <c>PUT /api/v1/me/gym-ascents/{ascentId}/time</c>. Undo sends the
/// answer's <c>from</c> and <c>fromIsWallClock</c> back the same way.
/// </summary>
public sealed class MoveLogRequest
{
    /// <summary>Gets or sets the new time: an instant, or with <see cref="TimeIsWallClock"/> a picked clock time whose offset is ignored.</summary>
    public DateTimeOffset? At { get; set; }

    /// <summary>Gets or sets a value indicating whether <see cref="At"/> is a picked clock time in the climber's zone.</summary>
    public bool TimeIsWallClock { get; set; }
}
