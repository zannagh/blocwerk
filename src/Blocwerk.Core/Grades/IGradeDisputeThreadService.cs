// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>
/// The discussion about a disputed grade, apart from the boulder's comments. It lives while the grade is disputed and goes
/// out of view when the setters decide; a new dispute starts an empty one.
/// </summary>
public interface IGradeDisputeThreadService
{
    /// <summary>The discussion of one grade, for somebody who may read the votes.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="includeClosed">Also the messages of a closed round (the history), not only its summary.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The open discussion, else the last closed one; null where there never was a dispute or the caller may not read.</returns>
    Task<GradeDisputeThread?> GetAsync(Guid boulderId, int lap, bool includeClosed = false, CancellationToken ct = default);

    /// <summary>Writes in the open discussion: for those who voted on the grade, and for those who decide on it.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="text">The message.</param>
    /// <param name="clientRequestId">A key that makes a replay from the offline queue harmless.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>The message.</returns>
    Task<GradeDisputeThreadMessage> PostAsync(Guid boulderId, int lap, string text, Guid? clientRequestId = null, CancellationToken ct = default);

    /// <summary>Removes a message: one's own, or any on a wall one administers, or by a moderator.</summary>
    /// <param name="messageId">The message.</param>
    /// <param name="ct">Cancels the write.</param>
    Task DeleteAsync(Guid messageId, CancellationToken ct = default);
}
