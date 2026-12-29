// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>What switching a gym's grades on does to one standing boulder.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="Name">Its name.</param>
/// <param name="Grade">Its grade now.</param>
/// <param name="LevelId">The level it gets.</param>
/// <param name="NewGrade">Its grade afterwards: another only when the grades so far are rough.</param>
/// <param name="SectionName">The section it hangs in.</param>
/// <param name="HoldColor">The colour of its holds.</param>
/// <param name="GradeStays">Whether its grade is its own, so it stays whatever level is picked for it.</param>
public sealed record SwitchOnBoulder(
    Guid Id, string Name, string? Grade, Guid LevelId, string? NewGrade, string SectionName, string? HoldColor, bool GradeStays);
