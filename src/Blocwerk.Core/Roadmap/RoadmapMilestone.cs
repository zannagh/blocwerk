// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Roadmap;

/// <summary>A release as its milestone says it.</summary>
/// <param name="Title">The whole title, "Website …" or "App …".</param>
/// <param name="About">The description, or null.</param>
/// <param name="Closed">Whether it is closed, so not coming any more.</param>
/// <param name="Due">The planned day, or the day it came out once closed; a day as written, in no time zone.</param>
public sealed record RoadmapMilestone(string Title, string? About, bool Closed, DateOnly? Due);
