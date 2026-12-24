// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>One kind of hold under a highlight: a button with its count, and how such a hold is drawn.</summary>
/// <param name="Key">What the scripts and the css call it.</param>
/// <param name="Name">The word on the button.</param>
/// <param name="Word">What its holds are, for the walk: "3 holds not found".</param>
/// <param name="Says">The walk's line about one of them, where the hold has no note of its own.</param>
/// <param name="Look">How it is drawn, on the photo and on the button.</param>
/// <param name="Holds">The holds.</param>
public sealed record WallHighlightChip(string Key, string Name, string Word, string Says, WallHighlightLook Look, IReadOnlyList<Guid> Holds);
