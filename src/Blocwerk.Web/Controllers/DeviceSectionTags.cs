// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Controllers;

/// <summary>A gym boulder's styles and hold types for the companion app. It names nobody.</summary>
/// <param name="Styles">The styles the gym named.</param>
/// <param name="HoldTypes">The hold types the gym named.</param>
/// <param name="VotedStyles">The other styles climbers named, the most named first.</param>
/// <param name="VotedHoldTypes">The other hold types climbers named, the most named first.</param>
public sealed record DeviceSectionTags(
    IReadOnlyList<string> Styles, IReadOnlyList<string> HoldTypes,
    IReadOnlyList<DeviceStyleCount> VotedStyles, IReadOnlyList<DeviceStyleCount> VotedHoldTypes)
{
    /// <summary>The app's shape of <paramref name="tags"/>, or null without them.</summary>
    public static DeviceSectionTags? From(SectionBoulderTags? tags) => tags is null ? null : new(
        BoulderStyles.Split(tags.Styles).Select(BoulderStyles.Label).ToList(),
        BoulderHoldTypes.ToNames(tags.HoldTypes),
        tags.VotedStyles.Select(v => new DeviceStyleCount(BoulderStyles.Label(v.Style), v.Count)).ToList(),
        tags.VotedHoldTypes.Select(v => new DeviceStyleCount(BoulderHoldTypes.Label(v.HoldType), v.Count)).ToList());
}
