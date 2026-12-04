// <copyright file="LookVerdict.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.LookOver;

/// <summary>How an old hold's picture compares with the new photo at its spot (<see cref="UnchangedLook"/>).</summary>
/// <param name="Picture">The best normalised correlation of the lightness, -1..1.</param>
/// <param name="Shift">How far the best match lies from the spot, in hold radii.</param>
/// <param name="Colour">How far the hold's colour is from the old one with the light taken out (Lab units), or null when not measured.</param>
internal readonly record struct LookVerdict(double Picture, double Shift, double? Colour)
{
    /// <summary>Gets a value indicating whether the hold looks unchanged: the same picture, hardly shifted, the same colour.</summary>
    public bool Unchanged => Picture >= UnchangedLook.MinPicture && Shift <= UnchangedLook.MaxShift && Colour <= UnchangedLook.MaxColour;
}
