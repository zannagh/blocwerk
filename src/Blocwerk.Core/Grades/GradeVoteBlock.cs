// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>One grade of a boulder and what climbers say about it; a circuit has one per graded number of laps.</summary>
/// <param name="Lap">The number of laps; 1 except on a circuit.</param>
/// <param name="SetGrade">The setters' grade as stored, or null.</param>
/// <param name="Disputed">Whether somebody disagrees and the setters have not decided yet.</param>
/// <param name="Votes">The votes per grade, easiest first, without names and without the set grade.</param>
/// <param name="Mine">The reader's own vote, or null.</param>
/// <param name="Below">The next easier grade that reads differently to them, or null.</param>
/// <param name="Above">The next harder one, or null.</param>
/// <param name="CanVote">Whether they may vote: a member who logged it and did not set it.</param>
/// <param name="CanDecide">Whether they decide on the grade.</param>
public sealed record GradeVoteBlock(
    int Lap,
    string? SetGrade,
    bool Disputed,
    IReadOnlyList<GradeVoteCount> Votes,
    GradeLabel? Mine,
    GradeLabel? Below,
    GradeLabel? Above,
    bool CanVote,
    bool CanDecide);
