// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Demo;

/// <summary>The app admin's look-over list of a demo wall: every name and photo a refresh copies from its source.</summary>
/// <param name="DemoWallId">The demo wall.</param>
/// <param name="ShareToken">Its read token; null until the first look-over is saved.</param>
/// <param name="SourceWallId">The wall it is copied from.</param>
/// <param name="SourceName">That wall's name.</param>
/// <param name="Items">The names first, then the photos.</param>
public sealed record DemoLookOverSheet(
    Guid DemoWallId, string? ShareToken, Guid SourceWallId, string SourceName, IReadOnlyList<DemoLookOverItem> Items);
