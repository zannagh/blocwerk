// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Sizes on the wall overlay that the browser keeps constant on screen: css divides them by the <c>--mark-zoom</c>
/// viewport.js writes when a zoom comes to rest, so a zoom needs no render. An svg attribute takes them for <c>stroke-width</c>; a radius has to be a style.
/// </summary>
public static class BrowserSize
{
    /// <summary>A length that thins with the zoom.</summary>
    /// <param name="units">The length at zoom 1, in the overlay's 0..100 units.</param>
    /// <returns>The css value.</returns>
    public static string Length(double units) => $"calc({N(units)}px / var(--mark-zoom, 1))";

    /// <summary>The point a mark shrinks toward, for the css of the new face (<c>--mark-at</c>).</summary>
    /// <param name="x">Across the overlay, 0..100.</param>
    /// <param name="y">Down the overlay, 0..100.</param>
    /// <returns>The style.</returns>
    public static string At(double x, double y) => $"--mark-at: {N(x)}px {N(y)}px";

    /// <summary>A number as css reads it.</summary>
    /// <param name="value">The number.</param>
    /// <returns>With a point, at most three places.</returns>
    public static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
