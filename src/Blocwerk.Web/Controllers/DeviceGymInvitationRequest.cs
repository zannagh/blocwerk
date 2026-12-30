// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app sends to invite somebody to help run a gym.</summary>
/// <param name="Role">Admin or Moderator.</param>
public sealed record DeviceGymInvitationRequest(string? Role);
