// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Demo;

/// <summary>A demo wall just made or refreshed by <see cref="DemoWallCopy"/>.</summary>
/// <param name="WallId">The demo wall.</param>
/// <param name="ShareToken">Its read token; null for a new demo nobody reads before its first look-over.</param>
/// <param name="Holds">Holds copied.</param>
/// <param name="Boulders">Boulders copied.</param>
/// <param name="Pseudonyms">Made-up climbers that stand in for the source wall's people.</param>
public sealed record DemoCopyResult(Guid WallId, string? ShareToken, int Holds, int Boulders, int Pseudonyms);
