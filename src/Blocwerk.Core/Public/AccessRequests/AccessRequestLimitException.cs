// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>An account asked for more new requests in a day than the limit allows.</summary>
public sealed class AccessRequestLimitException()
    : Services.UserFacingException("You have asked to join a lot of walls today. Try again tomorrow.");
