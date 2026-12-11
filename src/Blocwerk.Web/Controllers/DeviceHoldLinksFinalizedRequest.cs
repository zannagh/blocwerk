// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>PUT /api/v1/walls/{wallId}/hold-links/finalized</c>.</summary>
/// <param name="Finalized">True hides the link reminder until the wall's next generation; false shows it again.</param>
public sealed record DeviceHoldLinksFinalizedRequest(bool? Finalized);
