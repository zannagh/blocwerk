// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>One step of the "Usage" look (<see cref="WallUsageHighlight"/>): the holds with at least so many boulders.</summary>
/// <param name="Key">What the scripts call it.</param>
/// <param name="From">The fewest boulders of its holds.</param>
/// <param name="Name">The word on its chip and in the legend.</param>
/// <param name="Word">What its holds are.</param>
/// <param name="Says">The walk's line about one of them.</param>
/// <param name="Look">How they are drawn.</param>
public sealed record WallUsageStep(string Key, int From, string Name, string Word, string Says, WallHighlightLook Look);
