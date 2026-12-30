// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Grades;

/// <summary>One grade of a boulder and what climbers say about it; a circuit has one per graded number of laps.</summary>
/// <param name="Lap">The number of laps; 1 except on a circuit.</param>
/// <param name="SetGrade">The setters' grade as stored, or null.</param>
/// <param name="SetLabel">The same as the reader's scale names it, or null.</param>
/// <param name="Disputed">Whether somebody disagrees and the setters have not decided yet.</param>
/// <param name="Votes">The votes per grade, easiest first, without names and without the set grade.</param>
/// <param name="Leading">The other grade most people gave, while the setters have not decided; also for a boulder without a grade. Null when nothing waits.</param>
/// <param name="Mine">The reader's own vote, or null.</param>
/// <param name="Below">The next easier grade that reads differently to them, or null.</param>
/// <param name="Above">The next harder one, or null.</param>
/// <param name="CanVote">Whether they may vote: a member who logged it and did not set it, in a gym's section also who added it without running the gym.</param>
/// <param name="CanDecide">Whether they decide on the grade.</param>
/// <param name="Average">
/// What the climb counts as while disputed, for the web's mark; null for a read-only guest. Not part of the app's answer,
/// which reads <c>grade-disputes</c>.
/// </param>
/// <param name="Levels">The same votes in the gym's own levels, with the reader's; null where there are none and while they are off.</param>
/// <param name="OpenTop">
/// Whether the gym says only "at least" the set grade, which is then no vote. Not part of the app's answer, which has the
/// boulder's level: no <c>to</c>, and not <c>exact</c>.
/// </param>
public sealed record GradeVoteBlock(
    int Lap,
    string? SetGrade,
    string? SetLabel,
    bool Disputed,
    IReadOnlyList<GradeVoteCount> Votes,
    GradeLabel? Leading,
    GradeLabel? Mine,
    GradeLabel? Below,
    GradeLabel? Above,
    bool CanVote,
    bool CanDecide,
    [property: JsonIgnore] GradeAverage? Average = null,
    GradeLevelVotes? Levels = null,
    [property: JsonIgnore] bool OpenTop = false)
{
    /// <summary>
    /// What an ascent counts as while the grade is disputed, as a whole or in-between Font grade by the server's own rule,
    /// an open top included; null while that is the set grade, and for a read-only guest.
    /// </summary>
    public string? CountsAs => Average?.CountsAs;
}
