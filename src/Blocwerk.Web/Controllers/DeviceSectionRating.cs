// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The stars of a boulder in a gym's section.</summary>
/// <param name="Average">The average, or null without a rating.</param>
/// <param name="Count">How many rated it.</param>
/// <param name="Mine">The caller's stars, or null.</param>
public sealed record DeviceSectionRating(double? Average, int Count, int? Mine);
