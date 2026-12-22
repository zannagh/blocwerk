// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>A new invitation with its token, which is shown this once.</summary>
/// <param name="Token">What the link carries.</param>
/// <param name="ExpiresAt">When the link stops working.</param>
public sealed record GymInvitationCreated(string Token, DateTimeOffset ExpiresAt);
