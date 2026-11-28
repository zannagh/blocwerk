// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.OAuth;

/// <summary>A provider identity verified with the provider itself.</summary>
/// <param name="ProviderUserId">The provider's stable subject id.</param>
/// <param name="Name">The display name the provider reported.</param>
/// <param name="Provider">The provider: <c>github</c>, <c>google</c> or <c>microsoft</c>.</param>
public sealed record OAuthIdentity(string ProviderUserId, string Name, string Provider);
