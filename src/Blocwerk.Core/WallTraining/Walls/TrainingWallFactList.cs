// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>One list of <see cref="TrainingWallFacts"/>.</summary>
/// <param name="Heading">What the list says.</param>
/// <param name="Items">Its lines, in this order.</param>
public sealed record TrainingWallFactList(string Heading, IReadOnlyList<string> Items);
