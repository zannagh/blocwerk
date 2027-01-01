// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Public.AccessRequests;

namespace Blocwerk.Web.Controllers;

/// <summary>The requester's standing with a public wall.</summary>
/// <param name="Phase">One of canRequest, pending, notAccepted, alreadyMember or notTakingRequests.</param>
public sealed record AccessRequestStateResponse(
    string Phase, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccessRequestAccount? Account = null);
