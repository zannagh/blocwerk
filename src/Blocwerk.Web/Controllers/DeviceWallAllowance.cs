// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Allowances;

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's walls of their own.</summary>
/// <param name="HomeWalls">How many they own; a gym's walls do not count.</param>
/// <param name="Allowed">How many they may own; null for no limit.</param>
/// <param name="MayAdd">True when another wall can be added now.</param>
/// <param name="Request">Their newest request for one more, or null.</param>
public sealed record DeviceWallAllowance(int HomeWalls, int? Allowed, bool MayAdd, DeviceWallRequest? Request)
{
    /// <summary>The app's shape of <paramref name="mine"/>.</summary>
    public static DeviceWallAllowance From(WallAllowance mine) =>
        new(mine.HomeWalls, mine.Allowed, mine.MayAdd, mine.Request is { } request ? DeviceWallRequest.From(request) : null);
}
