// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>One page of the gyms.</summary>
/// <param name="Gyms">The gyms of the page, by name.</param>
/// <param name="NextPage">The page to ask for next, or null when this is the last one (or the last one served).</param>
public sealed record GymPage(IReadOnlyList<GymView> Gyms, int? NextPage);
