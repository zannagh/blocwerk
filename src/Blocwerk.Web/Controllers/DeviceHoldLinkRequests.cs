// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>POST /api/v1/walls/{wallId}/hold-links</c>: two holds on two panels that are the same physical hold.</summary>
/// <param name="HoldAId">A live hold of one panel.</param>
/// <param name="HoldBId">A live hold of another panel of the same wall.</param>
public sealed record DeviceHoldLinkRequest(Guid HoldAId, Guid HoldBId);

/// <summary>Body of <c>PUT /api/v1/walls/{wallId}/hold-links/finalized</c>.</summary>
/// <param name="Finalized">True hides the link reminder until the wall's next generation; false shows it again.</param>
public sealed record DeviceHoldLinksFinalizedRequest(bool? Finalized);
