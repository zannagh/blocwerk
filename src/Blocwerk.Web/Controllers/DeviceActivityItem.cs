// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>One activity row as the web wall and boulder pages list it.</summary>
/// <param name="Id">The row.</param>
/// <param name="Type">The kind, e.g. BoulderCreated, AttemptLogged, CommentAdded, BetaVideoUploaded, MemberJoined.</param>
/// <param name="UserId">The author, or null when shown as Ghost (an erased account or the system).</param>
/// <param name="UserName">The author's name as the web shows it.</param>
/// <param name="AvatarUrl">The author's avatar, or null.</param>
/// <param name="BoulderId">The boulder it is about, or null for a wall-wide row.</param>
/// <param name="Details">The row's free text, e.g. a boulder name or "12 holds detected".</param>
/// <param name="Timestamp">When it happened.</param>
/// <param name="SubjectUserId">The person a member row is about (joined, role changed, removed, left), or null.</param>
/// <param name="SubjectUserName">Their name as the web shows it, or null.</param>
/// <param name="AttemptId">The reader’s own linked attempt on the boulder feed, otherwise null.</param>
/// <param name="ClimbedOn">
/// On the boulder feed, for members: the day (yyyy-MM-dd) of a climb logged at a picked date, or the UTC day used by a legacy row.
/// Show it as it is, in no time zone. Otherwise null.
/// </param>
/// <param name="ClimbedAt">
/// On the boulder feed, for members: the moment of a climb logged as an instant. Show its
/// day in the reader's time zone. Null when the row's timestamp already gives the day; never set together with climbedOn.
/// </param>
/// <param name="Laps">On the boulder feed, for members: how many laps of a circuit were climbed, or null.</param>
public sealed record DeviceActivityItem(
    Guid Id,
    string Type,
    Guid? UserId,
    string UserName,
    string? AvatarUrl,
    Guid? BoulderId,
    string? Details,
    DateTimeOffset Timestamp,
    Guid? SubjectUserId = null,
    string? SubjectUserName = null,
    Guid? AttemptId = null,
    string? ClimbedOn = null,
    DateTimeOffset? ClimbedAt = null,
    int? Laps = null);
