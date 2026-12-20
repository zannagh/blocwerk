// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>POST /api/v1/gyms/{gymId}/ascents</c>.</summary>
public sealed class DeviceGymAscentRequest
{
    /// <summary>The grade, Font or V (e.g. <c>6B</c>, <c>V5</c>); stored as Font.</summary>
    public string? Grade { get; set; }

    /// <summary>Attempt, Send or Flash.</summary>
    public string? Type { get; set; }

    /// <summary>When it was climbed; now when left out.</summary>
    public DateTimeOffset? LoggedAt { get; set; }

    /// <summary>Optional replay key, unique per user: the same key again answers the climb already saved. Never the empty id.</summary>
    public Guid? ClientRequestId { get; set; }
}
