// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Allowances;

/// <summary>One wall of the person asking, and whether it is used.</summary>
/// <param name="Name">The wall.</param>
/// <param name="Boulders">How many boulders it has.</param>
/// <param name="LastClimbed">The last log on any of them, or null.</param>
public sealed record WallRequestWall(string Name, int Boulders, DateTimeOffset? LastClimbed);
