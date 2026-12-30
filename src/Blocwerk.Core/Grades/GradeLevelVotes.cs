// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Grades;

/// <summary>The votes on a boulder's grade in the levels of a gym with grades of its own, for whoever sees and votes in those.</summary>
/// <param name="Set">The boulder's level, or null.</param>
/// <param name="Votes">The votes per level, easiest first, without the boulder's own.</param>
/// <param name="Mine">The level the reader's vote was given in; null without a vote and for one given by grade.</param>
/// <param name="Below">The next easier level, or null.</param>
/// <param name="Above">The next harder one, or null.</param>
/// <param name="All">Every level of the gym, easiest first, the retired ones too. Not part of the app's answer, which has the offered ones beside the boulder.</param>
public sealed record GradeLevelVotes(
    GradeLevelName? Set,
    IReadOnlyList<GradeLevelVote> Votes,
    GradeLevelName? Mine,
    GradeLevelName? Below,
    GradeLevelName? Above,
    [property: JsonIgnore] IReadOnlyList<GymGradeLevel> All);
