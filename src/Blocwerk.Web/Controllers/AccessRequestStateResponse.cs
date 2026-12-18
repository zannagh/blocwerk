// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The requester's standing with a public wall.</summary>
/// <param name="Phase">One of canRequest, pending, notAccepted, alreadyMember or notTakingRequests.</param>
public sealed record AccessRequestStateResponse(string Phase);
