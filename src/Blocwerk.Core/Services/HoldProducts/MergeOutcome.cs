// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>What a merge did: the holds moved, the live ones that lost their set name, and on which walls.</summary>
internal sealed record MergeOutcome(int Moved, int Lost, IReadOnlyCollection<Guid> LostWalls, int ShapesLost = 0)
{
    public static MergeOutcome None { get; } = new(0, 0, []);

    public MergeOutcome Add(MergeOutcome other) => new(Moved + other.Moved, Lost + other.Lost, [.. LostWalls.Union(other.LostWalls)], ShapesLost + other.ShapesLost);
}
