// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Answer of <c>GET /api/v1/walls/{wallId}/hold-links</c>: the wall's linked twin holds, and for admins and moderators what
/// the web wall page's "link holds across panels" reminder says. The reminder shows while <see cref="PanelCount"/> is at
/// least 2 and <see cref="LinksFinalized"/> is false.
/// </summary>
/// <param name="PanelCount">The wall's live panels; null for a plain member.</param>
/// <param name="LinkCount">Hold pairs linked across them, counted between the live panels' live holds only; null for a plain member.</param>
/// <param name="LinksFinalized">True when an editor marked the links finished for the wall's current generation; null for a plain member.</param>
/// <param name="Pairs">
/// Every link row of the wall as <c>[holdAId, holdBId]</c>, ordered by the first id then the second: the twins
/// <c>BoulderHoldReconciler</c> merges into one physical hold (older generations included, as it uses them).
/// </param>
public sealed record WallHoldLinksResponse(int? PanelCount, int? LinkCount, bool? LinksFinalized, IReadOnlyList<Guid[]> Pairs);
