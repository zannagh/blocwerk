// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/gyms/{gymId}/claims</c>.</summary>
public sealed class DeviceGymClaimBody
{
    /// <summary>Climber, Staff or Operator: what the person has to do with the gym.</summary>
    public string? Relation { get; set; }

    /// <summary>Why they should maintain the gym, at most 1000 characters.</summary>
    public string? Reason { get; set; }
}
