// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>One boulder in the list shown before a gym's levels are switched on.</summary>
/// <param name="Boulder">The boulder.</param>
/// <param name="Before">Its grade now, as written.</param>
/// <param name="After">Its grade with the level picked.</param>
/// <param name="LevelId">The level picked.</param>
/// <param name="Offered">The levels that can be picked.</param>
public sealed record SwitchOnRow(SwitchOnBoulder Boulder, string Before, string After, Guid LevelId, IReadOnlyList<GymGradeLevel> Offered);
