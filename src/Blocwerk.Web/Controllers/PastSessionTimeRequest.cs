// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Body of <c>PUT /api/v1/me/sessions/{id}/time</c>. Undo sends the answer's <c>from</c> back the same way.
/// </summary>
public sealed class PastSessionTimeRequest
{
    /// <summary>
    /// Gets or sets the new start, as ISO 8601 with <c>Z</c> or an offset (<c>2026-12-14T18:00:00+01:00</c>). A time without
    /// one is refused: it would be read in the server's zone.
    /// </summary>
    public string? StartedAt { get; set; }

    /// <summary>Gets or sets the new length, 10 to 720 minutes.</summary>
    public int? Minutes { get; set; }

    /// <summary>The refusal of this body, or null when it can be tried.</summary>
    /// <param name="start">The start as the instant it names.</param>
    /// <returns>The refusal, or null.</returns>
    public string? Refusal(out DateTimeOffset start) =>
        !new PastSessionRequest { StartedAt = StartedAt }.TryStart(out start) ? PastSessionRequest.StartMessage
        : Minutes is null ? PastSessionRequest.MinutesMessage
        : null;
}
