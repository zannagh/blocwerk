// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Gyms;

/// <summary>Styles and hold types named together: one person's vote, or what a gym does not show.</summary>
/// <param name="Styles">The styles.</param>
/// <param name="HoldTypes">The hold types.</param>
public sealed record SectionStyleChoice(BoulderStyle Styles, BoulderHoldType HoldTypes)
{
    /// <summary>The most one person says about one boulder, styles and hold types together.</summary>
    public const int Most = 3;

    /// <summary>The refusal of a style or hold type that is not one of the built-in ones.</summary>
    public const string UnknownMessage = "Pick from the styles and hold types offered.";

    /// <summary>Gets a value indicating whether nothing is named.</summary>
    public bool IsEmpty => Styles == BoulderStyle.None && HoldTypes == BoulderHoldType.None;

    /// <summary>Gets how many are named.</summary>
    public int Count => BitOperations.PopCount((uint)Styles) + BitOperations.PopCount((uint)HoldTypes);

    /// <summary>Refuses anything but the built-in styles and hold types.</summary>
    /// <returns>This choice.</returns>
    public SectionStyleChoice EnsureKnown() =>
        (Styles & ~BoulderStyles.Mask) == 0 && (HoldTypes & ~BoulderHoldTypes.Mask) == 0 ? this : throw new UserFacingException(UnknownMessage);

    /// <summary>All of this choice, then of <paramref name="other"/> as far as there is room, each in its fixed order.</summary>
    /// <param name="other">The choice that comes second.</param>
    /// <returns>At most <see cref="Most"/>, unless this one already has more.</returns>
    public SectionStyleChoice Join(SectionStyleChoice other)
    {
        var joined = this;
        foreach (var style in BoulderStyles.Split(other.Styles & ~Styles))
        {
            joined = joined.Count < Most ? joined with { Styles = joined.Styles | style } : joined;
        }

        foreach (var type in BoulderHoldTypes.Split(other.HoldTypes & ~HoldTypes))
        {
            joined = joined.Count < Most ? joined with { HoldTypes = joined.HoldTypes | type } : joined;
        }

        return joined;
    }
}
