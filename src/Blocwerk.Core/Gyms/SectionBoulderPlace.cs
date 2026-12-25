// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>Where a boulder stands on its section's floor of the gym's map, in that floor's units.</summary>
/// <param name="X">From the left.</param>
/// <param name="Y">From the top.</param>
public sealed record SectionBoulderPlace(double X, double Y);
