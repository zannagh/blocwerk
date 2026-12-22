// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>
/// What one climber's log entries on one boulder come to: the entry that counts, with the grade it counts at. On a
/// circuit that is the send or flash with the highest score at its number of laps, so three laps sent beat one lap
/// flashed. On any other boulder every entry has the same grade and the best type decides.
/// </summary>
/// <param name="Type">The best result.</param>
/// <param name="Grade">The grade it counts at.</param>
/// <param name="Laps">The finished laps, or null when the entry says none.</param>
/// <param name="Score">Its score with the flash bonus; 0 when nothing was sent or the grade is unknown.</param>
public sealed record BestAttempt(AttemptType Type, string? Grade, int? Laps, int Score)
{
    /// <summary>The best of <paramref name="attempts"/>, which are one climber's entries on one boulder.</summary>
    /// <param name="attempts">At least one entry, with its boulder loaded.</param>
    /// <returns>The entry that counts.</returns>
    public static BestAttempt Of(IEnumerable<Attempt> attempts) => attempts
        .Select(From)
        .OrderByDescending(a => a.Score)
        .ThenByDescending(a => a.Type)
        .ThenByDescending(a => a.Laps ?? 1)
        .First();

    private static BestAttempt From(Attempt attempt)
    {
        var grade = LapGrades.GradeFor(attempt.Boulder.Grade, attempt.Boulder.LapGrades, attempt.Laps);
        var score = attempt.Type < AttemptType.Send ? 0 : GradeScoring.GetScore(grade, attempt.Type == AttemptType.Flash);
        return new BestAttempt(attempt.Type, grade, attempt.Laps, score);
    }
}
