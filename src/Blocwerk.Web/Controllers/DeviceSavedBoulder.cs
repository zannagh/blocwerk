// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The boulder as a create, a revise or a publish left it.</summary>
/// <param name="BoulderId">The boulder.</param>
/// <param name="WallId">Its wall.</param>
/// <param name="Name">Its name.</param>
/// <param name="Grade">Its grade, or null.</param>
/// <param name="IsDraft">True while not published.</param>
/// <param name="IsHistoric">True when its holds are of an earlier state of the wall.</param>
/// <param name="HoldCount">How many holds it has.</param>
/// <param name="Notice">What the setter should hear about the save; usually null.</param>
public sealed record DeviceSavedBoulder(
    Guid BoulderId,
    Guid WallId,
    string Name,
    string? Grade,
    bool IsDraft,
    bool IsHistoric,
    int HoldCount,
    string? Notice);
