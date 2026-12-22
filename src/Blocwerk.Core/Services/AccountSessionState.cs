// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>What a browser session has to know about the account it acts as.</summary>
/// <param name="MaySignIn">False for a deleted or suspended account and for rows nobody signs in to.</param>
/// <param name="SessionsEndedAt">When the person last ended all their sessions, or null.</param>
public sealed record AccountSessionState(bool MaySignIn, DateTimeOffset? SessionsEndedAt);
