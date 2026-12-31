// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Roadmap;

/// <summary>What a stop of the roadmap is.</summary>
public enum RoadmapStopKind
{
    /// <summary>The release that is out now.</summary>
    Out,

    /// <summary>An open milestone.</summary>
    Coming,

    /// <summary>The items without a milestone.</summary>
    Later,
}
