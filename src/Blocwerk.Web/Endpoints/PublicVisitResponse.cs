// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Endpoints;

/// <summary>A new visit to a public wall, for an app reading it with no account.</summary>
/// <param name="Visit">The visit's token: the <c>{visit}</c> of <c>/api/walls/{w}/visits/{visit}/…</c>.</param>
/// <param name="ExpiresAt">When the token stops opening anything; ask for a new visit after that.</param>
public sealed record PublicVisitResponse(string Visit, DateTimeOffset ExpiresAt);
