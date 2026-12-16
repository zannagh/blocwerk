// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Demo;

/// <summary>
/// What the app admin's demo card on a wall page shows: on a demo wall, its source; on any other wall, the demo made from
/// it, if there is one.
/// </summary>
/// <param name="IsDemo">The page's wall is a demo wall.</param>
/// <param name="DemoWallId">The demo wall (the page's own, or the one made from it), or null for none yet.</param>
/// <param name="ShareToken">The demo's read token, or null.</param>
/// <param name="SourceWallId">The wall the demo is copied from, or null.</param>
/// <param name="SourceName">That wall's name, or null.</param>
public sealed record DemoCard(bool IsDemo, Guid? DemoWallId, string? ShareToken, Guid? SourceWallId, string? SourceName);
