// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests;

/// <summary>Runs alone: it asserts a wall-clock bound, which the other test classes' parallel load would otherwise inflate.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingMeasureCollection
{
    public const string Name = "Timing measurements";
}
