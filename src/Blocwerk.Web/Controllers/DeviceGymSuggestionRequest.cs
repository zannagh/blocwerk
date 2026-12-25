// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/gyms/requests</c>.</summary>
public sealed class DeviceGymSuggestionRequest
{
    /// <summary>The gym's name, at most 256 characters.</summary>
    public string? Name { get; set; }

    /// <summary>Its address or only the town, at most 512 characters.</summary>
    public string? Address { get; set; }

    /// <summary>Optional; an http or https address, at most 256 characters.</summary>
    public string? Website { get; set; }

    /// <summary>Climber, Staff or Operator: what the caller has to do with the gym.</summary>
    public string? Relation { get; set; }

    /// <summary>Why it should be added, at most 1000 characters.</summary>
    public string? Reason { get; set; }
}
