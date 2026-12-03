// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>What the signed-in person has to do with Wall Training.</summary>
public readonly record struct TrainingEntry(bool Enabled, bool HasProjects)
{
    public bool Visible => Enabled || HasProjects;
}
