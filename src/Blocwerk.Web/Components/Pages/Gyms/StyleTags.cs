// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>Sets of styles and hold types as one list of chips. A single tag is a choice with one of them.</summary>
internal static class StyleTags
{
    /// <summary>Nothing named.</summary>
    public static readonly SectionStyleChoice None = new(BoulderStyle.None, BoulderHoldType.None);

    /// <summary>The single tags of a choice, styles first, each in its fixed order.</summary>
    public static IEnumerable<SectionStyleChoice> Split(SectionStyleChoice of) =>
        BoulderStyles.Split(of.Styles).Select(s => None with { Styles = s })
            .Concat(BoulderHoldTypes.Split(of.HoldTypes).Select(t => None with { HoldTypes = t }));

    public static SectionStyleChoice With(SectionStyleChoice a, SectionStyleChoice b) => new(a.Styles | b.Styles, a.HoldTypes | b.HoldTypes);

    public static SectionStyleChoice Without(SectionStyleChoice a, SectionStyleChoice b) => new(a.Styles & ~b.Styles, a.HoldTypes & ~b.HoldTypes);

    public static SectionStyleChoice Toggle(SectionStyleChoice of, SectionStyleChoice tag) => new(of.Styles ^ tag.Styles, of.HoldTypes ^ tag.HoldTypes);

    public static bool Has(SectionStyleChoice of, SectionStyleChoice tag) => (of.Styles & tag.Styles) != 0 || (of.HoldTypes & tag.HoldTypes) != 0;

    public static string Label(SectionStyleChoice tag) =>
        tag.Styles != BoulderStyle.None ? BoulderStyles.Label(tag.Styles) : BoulderHoldTypes.Label(tag.HoldTypes);

    public static string Icon(SectionStyleChoice tag) =>
        tag.Styles != BoulderStyle.None ? BoulderStyles.Icon(tag.Styles) : BoulderHoldTypes.Icon(tag.HoldTypes);
}
