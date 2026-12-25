// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>
/// A section on a floor. <see cref="Id"/> is the section's wall id. <see cref="Name"/> is set only where a draft changes it (a new
/// section, or a rename): null means as the section is called now, so an old draft never undoes a rename made elsewhere.
/// <see cref="Points"/> null: listed on the floor but not drawn.
/// </summary>
public sealed record GymMapSection(Guid Id, string? Name, IReadOnlyList<GymMapPoint>? Points);
