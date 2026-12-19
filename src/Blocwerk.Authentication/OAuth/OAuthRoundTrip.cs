// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.OAuth;

/// <summary>What <see cref="OAuthRoundTripCookie"/> sealed for one round trip.</summary>
/// <param name="Provider">The provider the round trip went out to.</param>
/// <param name="Nonce">A per-round-trip secret the provider echoes back, or empty when it uses none.</param>
/// <param name="Persistent">The choice made on the antiforgery-protected sign-in form.</param>
public sealed record OAuthRoundTrip(string Provider, string Nonce, bool Persistent = false);
