// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A new invitation to help run a gym, answered this once.</summary>
/// <param name="Token">What the link carries.</param>
/// <param name="Url">The full link to pass on, as the web makes it.</param>
/// <param name="ExpiresAt">When the link stops working.</param>
public sealed record DeviceGymInvitationLink(string Token, string Url, DateTimeOffset ExpiresAt);
