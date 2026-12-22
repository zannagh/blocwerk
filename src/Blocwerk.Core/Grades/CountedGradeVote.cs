// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Grades;

/// <summary>A vote that counts (<see cref="GradeVoteQuery"/>), next to the set grade as it is now.</summary>
/// <param name="Id">The vote.</param>
/// <param name="BoulderId">The boulder.</param>
/// <param name="UserId">Whose vote it is; never shown.</param>
/// <param name="Lap">The graded number of laps.</param>
/// <param name="Grade">What it felt like, in Font.</param>
/// <param name="SetGrade">The set grade of that number of laps.</param>
/// <param name="IsOpen">Whether nobody has decided since it was cast.</param>
/// <param name="CreatedAt">When the person first voted.</param>
/// <param name="UpdatedAt">When they last did.</param>
internal sealed record CountedGradeVote(
    Guid Id,
    Guid BoulderId,
    Guid UserId,
    int Lap,
    string Grade,
    string? SetGrade,
    bool IsOpen,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>Whether the setters are asked to look at the grade because of this vote.</summary>
    public bool Disagrees => IsOpen && !SameGrade(Grade, SetGrade);

    /// <summary>Whether two grades are the same climb's grade, whatever scale they are written in; no grade equals no grade.</summary>
    public static bool SameGrade(string? one, string? other) =>
        GradeScoring.GetScore(one, isFlash: false) == GradeScoring.GetScore(other, isFlash: false);
}
