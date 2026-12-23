// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Feed;

namespace Blocwerk.Web.State;

/// <summary>What a circuit's components have not been told yet, because its browser was away.</summary>
/// <param name="Changes">The evicted cache entries, each once; two boulders of a wall are the whole wall.</param>
/// <param name="Viewers">The walls the circuit's viewer changed on.</param>
/// <param name="Deliveries">The feed per wall: its events in order as one delivery, then a resync if there was one.</param>
public sealed record AwayNews(
    IReadOnlyList<WallCacheChange> Changes, IReadOnlyList<Guid> Viewers, IReadOnlyList<FeedDelivery> Deliveries);
