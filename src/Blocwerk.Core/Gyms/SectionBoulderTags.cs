// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>What a gym's boulder is like: the gym's word, and what climbers named beside it. It names nobody.</summary>
/// <param name="Styles">The styles the gym named.</param>
/// <param name="HoldTypes">The hold types the gym named.</param>
/// <param name="VotedStyles">The other styles climbers named, the most named first.</param>
/// <param name="VotedHoldTypes">The other hold types climbers named, the most named first.</param>
public sealed record SectionBoulderTags(
    BoulderStyle Styles,
    BoulderHoldType HoldTypes,
    IReadOnlyList<SectionStyleCount> VotedStyles,
    IReadOnlyList<SectionHoldTypeCount> VotedHoldTypes);
