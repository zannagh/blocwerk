// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>A new place for a boulder, or none any more. An input without one of these leaves the place as it is.</summary>
/// <param name="To">The place, or null to take it away.</param>
public sealed record SectionBoulderPlaceChange(SectionBoulderPlace? To);
