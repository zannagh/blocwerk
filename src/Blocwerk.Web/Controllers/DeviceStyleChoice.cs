// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>Styles and hold types by name, as the companion app sends and reads them. A list left out names none.</summary>
/// <param name="Styles">The styles.</param>
/// <param name="HoldTypes">The hold types.</param>
public sealed record DeviceStyleChoice(IReadOnlyList<string?>? Styles, IReadOnlyList<string?>? HoldTypes)
{
    /// <summary>The app's shape of <paramref name="choice"/>.</summary>
    public static DeviceStyleChoice From(SectionStyleChoice choice) => new(
        BoulderStyles.Split(choice.Styles).Select(BoulderStyles.Label).ToList(), BoulderHoldTypes.ToNames(choice.HoldTypes));

    /// <summary>The styles named, or null when the list was left out; a name that is none is refused.</summary>
    public static BoulderStyle? ReadStyles(IReadOnlyList<string?>? names) => names?.Aggregate(
        BoulderStyle.None,
        (all, name) => all | (BoulderStyles.FromSlug(name) ?? throw new UserFacingException(SectionStyleChoice.UnknownMessage)));

    /// <summary>As <see cref="ReadStyles"/> for hold types.</summary>
    public static BoulderHoldType? ReadHoldTypes(IReadOnlyList<string?>? names) => names?.Aggregate(
        BoulderHoldType.None,
        (all, name) => all | (BoulderHoldTypes.FromSlug(name) ?? throw new UserFacingException(SectionStyleChoice.UnknownMessage)));
}
