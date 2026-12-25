// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The hold that is left after making a virtual hold actual or joining two.</summary>
/// <param name="HoldId">The hold.</param>
public sealed record DeviceVirtualHoldResult(Guid HoldId);
