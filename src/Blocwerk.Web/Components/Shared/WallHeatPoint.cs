// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>A used hold for the heat map, with the names usage-heat.js reads.</summary>
/// <param name="X">Its place across the photo, 0 to 1.</param>
/// <param name="Y">Its place down the photo, 0 to 1.</param>
/// <param name="R">Its radius, a part of the photo.</param>
/// <param name="C">How many boulders use it.</param>
public sealed record WallHeatPoint(double X, double Y, double R, int C);
