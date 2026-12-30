// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>A user as the administration lists them for the Wall Training switch.</summary>
/// <param name="Enabled">It is on for them, by their own switch or because the instance is open to everybody.</param>
/// <param name="Decided">An administrator switched it on or off for them; false: they get what the instance says.</param>
public sealed record TrainingUserRow(Guid UserId, string Name, bool Enabled, bool Hidden, int Projects, bool Decided = false);
