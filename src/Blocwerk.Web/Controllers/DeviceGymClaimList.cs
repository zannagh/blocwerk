// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's own claims.</summary>
/// <param name="Claims">The claims, the newest first.</param>
public sealed record DeviceGymClaimList(IEnumerable<DeviceGymClaim> Claims);
