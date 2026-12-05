// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>A user as the administration lists them for the Wall Training switch.</summary>
public sealed record TrainingUserRow(Guid UserId, string Name, bool Enabled, bool Hidden, int Projects);
