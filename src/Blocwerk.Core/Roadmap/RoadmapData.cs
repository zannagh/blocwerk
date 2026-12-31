// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Roadmap;

/// <summary>What GitHub says about the roadmap.</summary>
/// <param name="Items">The issues that may be shown and could be read.</param>
/// <param name="Milestones">The releases, open and closed.</param>
public sealed record RoadmapData(IReadOnlyList<RoadmapItem> Items, IReadOnlyList<RoadmapMilestone> Milestones);
