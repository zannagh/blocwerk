// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Gyms;

/// <summary>One page of a person's climbs in a gym.</summary>
/// <param name="Ascents">The climbs of the page, newest first.</param>
/// <param name="NextPage">The page to ask for next, or null when this is the last one (or the last one served).</param>
public sealed record GymAscentPage(IReadOnlyList<GymAscent> Ascents, int? NextPage);
