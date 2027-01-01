// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;

namespace Blocwerk.Web.Controllers;

/// <summary>One thing that waits for the caller.</summary>
/// <param name="Kind">Report, AccessRequest, GymSuggestion, WallRequest, GymClaim, WallUpdate, DisputedGrade, HoldProduct, TrainingPhotos or NewGym.</param>
/// <param name="Group">Reports, PeopleAsking, WallsAndBoulders, Approvals or NewGyms.</param>
/// <param name="Id">The request, report, update, product, gym or boulder; empty for the training photos.</param>
/// <param name="Title">The headline.</param>
/// <param name="Text">What somebody wrote, or null.</param>
/// <param name="Detail">The line of facts, or null.</param>
/// <param name="Time">Since when it waits.</param>
/// <param name="Path">The website page that shows it.</param>
/// <param name="WallId">The wall, or null.</param>
/// <param name="GymId">The gym, or null.</param>
/// <param name="Grade">The question of a disputed grade, or null.</param>
/// <param name="Answers">The answers the caller may give; empty when the page is needed.</param>
/// <param name="Website">The website of a suggested gym, or null.</param>
/// <param name="Email">Of an access request whose person was told: their address; otherwise null.</param>
/// <param name="EmailConfirmed">Whether that address is confirmed.</param>
public sealed record DeviceAttentionEntry(
    string Kind,
    string Group,
    Guid Id,
    string Title,
    string? Text,
    string? Detail,
    DateTimeOffset Time,
    string Path,
    Guid? WallId,
    Guid? GymId,
    DeviceAttentionGrade? Grade,
    IReadOnlyList<string> Answers,
    string? Website,
    string? Email,
    bool EmailConfirmed)
{
    /// <summary>The app's shape of <paramref name="entry"/>.</summary>
    public static DeviceAttentionEntry From(AttentionEntry entry) => new(
        entry.Kind.ToString(),
        AttentionGroups.Of(entry.Kind).ToString(),
        entry.Id,
        entry.Title,
        entry.Text,
        entry.Detail,
        entry.At,
        entry.Link,
        entry.WallId,
        entry.GymId,
        entry.Grade is { } grade ? new DeviceAttentionGrade(grade.Lap, grade.SetGrade, grade.MoveTo) : null,
        entry.Answers.Select(a => a.ToString()).ToList(),
        entry.Website,
        entry.Email,
        entry.EmailConfirmed);
}
