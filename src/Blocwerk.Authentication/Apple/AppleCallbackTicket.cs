// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Apple;

/// <summary>
/// What Apple's form POST left for the rest of the round trip: its OAuth state and the name Apple sends on the first
/// authorization only (null otherwise). The nonce the identity token must answer stays in the browser's round-trip
/// cookie, which only <c>/account/callback</c> reads.
/// </summary>
public sealed record AppleCallbackTicket(string State, string? Name, DateTimeOffset ExpiresAt);
