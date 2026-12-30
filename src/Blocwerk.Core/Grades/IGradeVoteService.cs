// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Grades;

/// <summary>What climbers say about a boulder's grade, and the setters' decision on it.</summary>
public interface IGradeVoteService
{
    /// <summary>The boulder's grades with their votes, for a member of its wall.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>One block per graded number of laps; empty for anybody who is not on the wall, and on a tablet nobody has picked.</returns>
    Task<IReadOnlyList<GradeVoteBlock>> GetAsync(Guid boulderId, CancellationToken ct = default);

    /// <summary>Sets the caller's vote. The same vote again changes nothing.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="grade">What it felt like, in either scale. A label that reads like the set grade is the set grade.</param>
    /// <param name="seen">The set grade the person saw, or null when the caller cannot say.</param>
    /// <param name="ct">Cancels the write.</param>
    Task<GradeVote> CastAsync(Guid boulderId, int lap, string grade, GradeSeen? seen, CancellationToken ct = default);

    /// <summary>
    /// Sets the caller's vote to one of the gym's own levels. The boulder's level, and any whose range holds its grade, says
    /// that it felt right; another one is a vote for what that level counts as.
    /// </summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="levelId">The level. One the gym does not offer, or any while its own grades are off, is refused.</param>
    /// <param name="seen">The set grade the person saw, or null when the caller cannot say.</param>
    /// <param name="ct">Cancels the write.</param>
    Task<GradeVote> CastLevelAsync(Guid boulderId, int lap, Guid levelId, GradeSeen? seen, CancellationToken ct = default);

    /// <summary>Takes the caller's own vote back. No vote is no error.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="ct">Cancels the write.</param>
    Task WithdrawAsync(Guid boulderId, int lap, CancellationToken ct = default);

    /// <summary>Keeps or moves the set grade and settles its votes.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="decision">What is decided, and what was seen.</param>
    /// <param name="ct">Cancels the write.</param>
    Task DecideAsync(Guid boulderId, GradeDecision decision, CancellationToken ct = default);
}
