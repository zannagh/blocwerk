// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>A section with the boulders that hung there on one day.</summary>
/// <param name="Id">The section.</param>
/// <param name="Name">Its name.</param>
/// <param name="Boulders">The boulders, the latest set first.</param>
public sealed record GymDaySection(Guid Id, string Name, IReadOnlyList<GymDayBoulder> Boulders);
