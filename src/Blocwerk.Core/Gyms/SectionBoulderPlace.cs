// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Gyms;

/// <summary>Where a boulder stands on its section's floor of the gym's map, in that floor's units.</summary>
/// <remarks>Both are required in a body: one left out would else be read as 0 and move the boulder.</remarks>
/// <param name="X">From the left.</param>
/// <param name="Y">From the top.</param>
public sealed record SectionBoulderPlace([property: JsonRequired] double X, [property: JsonRequired] double Y);
