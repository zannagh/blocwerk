// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>The discussion about one grade of a boulder.</summary>
/// <param name="Lap">The graded number of laps.</param>
/// <param name="IsOpen">Whether the grade is still disputed. Otherwise this is the last closed round, without its messages unless asked for.</param>
/// <param name="SetGrade">The set grade when the round opened.</param>
/// <param name="OpenedAt">When the round opened.</param>
/// <param name="ResolvedAt">When it closed; null while open.</param>
/// <param name="ResolvedGrade">The set grade after it closed.</param>
/// <param name="MessageCount">How many messages the round has, with those of the earlier rounds of the same dispute (see <see cref="GradeDisputeThreadMessage.IsEarlier"/>).</param>
/// <param name="CanPost">Whether the caller may write in it: only while open, and not for a read-only guest.</param>
/// <param name="Messages">The messages, oldest first.</param>
public sealed record GradeDisputeThread(
    int Lap,
    bool IsOpen,
    string? SetGrade,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ResolvedAt,
    string? ResolvedGrade,
    int MessageCount,
    bool CanPost,
    IReadOnlyList<GradeDisputeThreadMessage> Messages);

/// <summary>One message of a discussion.</summary>
/// <param name="Id">The message.</param>
/// <param name="AuthorId">The author; <see cref="Guid.Empty"/> where the reader may not know the account (a gym's section).</param>
/// <param name="AuthorName">The name shown.</param>
/// <param name="HasAvatar">Whether the author has a picture.</param>
/// <param name="IsDecider">Whether the author is one of those who decide on the grade.</param>
/// <param name="Text">The text.</param>
/// <param name="CreatedAt">When it was written.</param>
/// <param name="CanDelete">Whether the caller may remove it.</param>
/// <param name="IsEarlier">Whether it belongs to an earlier round of the same grade that lapsed without a decision, shown above the open one.</param>
public sealed record GradeDisputeThreadMessage(
    Guid Id,
    Guid AuthorId,
    string AuthorName,
    bool HasAvatar,
    bool IsDecider,
    string Text,
    DateTimeOffset CreatedAt,
    bool CanDelete,
    bool IsEarlier = false);
