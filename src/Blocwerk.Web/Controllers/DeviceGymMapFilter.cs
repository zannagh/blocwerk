// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>What a person left filtered on a gym's map, as the companion app reads and writes it.</summary>
/// <param name="Colors">The colour keys; empty for none. Unknown ones are dropped on saving.</param>
/// <param name="From">The easiest grade, or null.</param>
/// <param name="To">The hardest grade, or null.</param>
/// <param name="Like">The style slug the boulders are like, or null.</param>
public sealed record DeviceGymMapFilter(IReadOnlyList<string>? Colors, string? From, string? To, string? Like)
{
    /// <summary>The app's shape of <paramref name="memory"/>.</summary>
    public static DeviceGymMapFilter Of(GymFilterMemory memory) => new(memory.Colors, memory.From, memory.To, memory.Like);

    /// <summary>The filter to keep.</summary>
    public GymFilterMemory ToMemory() => new(Colors ?? [], From, To, Like);
}
