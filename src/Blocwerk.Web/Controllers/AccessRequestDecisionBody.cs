// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of an admin's decision on a request.</summary>
public sealed class AccessRequestDecisionBody
{
    /// <summary>Gets or sets one of approve, approveAsGuest, decline or declineAndBlock.</summary>
    public string? Action { get; set; }
}
