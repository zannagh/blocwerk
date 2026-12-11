// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.HoldLinks;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Answer of <c>GET /api/v1/walls/{wallId}/hold-link-suggestions</c>: holds of two panel photos on the same spot of the 3D
/// model that are not linked, closest first. Empty without a 3D model.
/// </summary>
/// <param name="Suggestions">The pending suggestions.</param>
public sealed record DeviceHoldLinkSuggestions(IReadOnlyList<HoldLinkSuggestionView> Suggestions);
