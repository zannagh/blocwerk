// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app sends to open or accept an invitation. In the body, so that the token is in no address and no log.</summary>
/// <param name="Token">What stands behind the # of the link.</param>
public sealed record DeviceGymInvitationTokenRequest(string? Token);
