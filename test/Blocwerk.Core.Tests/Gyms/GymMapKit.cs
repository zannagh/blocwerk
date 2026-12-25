// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the tests of a gym's map share: a few maps.</summary>
internal static class GymMapKit
{
    public static GymMapPoint[] Square(double x = 1, double y = 1, double side = 4) =>
        [new(x, y), new(x + side, y), new(x + side, y + side), new(x, y + side)];

    public static GymMapSection Section(Guid id, string? name = null, double x = 1) => new(id, name, Square(x));

    public static GymMapFloor Floor(params GymMapSection[] sections) => new(Guid.NewGuid(), "Ground floor", 20, 20, null, [], sections, []);

    public static GymMapDocument Map(params GymMapSection[] sections) => new([Floor(sections)]);
}
