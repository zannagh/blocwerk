// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Controllers;

/// <summary>The body of the look-over's group actions.</summary>
/// <param name="FindingIds">The findings the caller showed and confirmed; only those that still qualify are acted on.</param>
/// <param name="Kind">For <c>settle</c>: UnsureMatch, SameSpot, DiscardedDetection or UnsureLink.</param>
/// <param name="OnlyWithoutBoulders">For <c>settle</c>: only the findings whose hold no current boulder uses.</param>
/// <param name="OnlyCovered">For <c>remove-unused</c>: only the holds that lie under a new hold.</param>
public sealed record LookOverBulkRequest(
    IReadOnlyCollection<Guid>? FindingIds,
    [property: JsonConverter(typeof(JsonStringEnumConverter<LookOverFindingKind>))] LookOverFindingKind? Kind = null,
    bool OnlyWithoutBoulders = false,
    bool OnlyCovered = false);
