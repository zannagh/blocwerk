// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;

namespace Blocwerk.Web.Controllers;

/// <summary>The answer of every grade vote route.</summary>
/// <param name="Laps">One block per graded number of laps; a single one unless the boulder is a circuit.</param>
public sealed record DeviceGradeVotes(IReadOnlyList<GradeVoteBlock> Laps);
