// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/visit/{token}/start</c>.</summary>
public sealed class VisitStartRequest
{
    /// <summary>A random id the device keeps for this link: a retry with the same claim gets the same visit.</summary>
    public Guid? Claim { get; set; }
}
