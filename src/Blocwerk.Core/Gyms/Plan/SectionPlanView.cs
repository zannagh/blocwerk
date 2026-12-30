// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>One open section in a gym's setting plan.</summary>
/// <param name="SectionId">The section.</param>
/// <param name="Name">Its name.</param>
/// <param name="Day">The day of the next reset, or null.</param>
/// <param name="OwnFinishBy">The finishing time of this date alone, or null for the gym's usual one.</param>
/// <param name="FinishBy">By when setting is finished.</param>
/// <param name="ResetToday">How many boulders the plan archived today that are still archived; 0 for none.</param>
/// <param name="Boulders">How many boulders stand there.</param>
/// <param name="Suggestion">A day to take while there is none; only for who runs the gym.</param>
public sealed record SectionPlanView(
    Guid SectionId, string Name, DateOnly? Day, TimeOnly? OwnFinishBy, TimeOnly FinishBy, int ResetToday, int Boulders,
    ResetSuggestion? Suggestion = null);
