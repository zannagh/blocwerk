// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Roadmap;

/// <summary>A row of releases.</summary>
/// <param name="Title">"Website" or "iPhone app".</param>
/// <param name="Stops">Out now first, then by version, then Later.</param>
public sealed record RoadmapLane(string Title, IReadOnlyList<RoadmapStop> Stops);
