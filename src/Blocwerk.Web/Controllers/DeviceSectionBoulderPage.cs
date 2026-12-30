// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>One boulder of a gym's section as the companion app reads it: what the web's page shows the same reader.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="GymId">The gym.</param>
/// <param name="GymName">The gym's name.</param>
/// <param name="SectionId">The section.</param>
/// <param name="SectionName">The section's name.</param>
/// <param name="IsSectionClosed">Whether the section is closed: read, and nothing more.</param>
/// <param name="Name">The boulder's name, or its colour's.</param>
/// <param name="Grade">Its grade as a Font label, or null; the app shows it in the scale of the profile.</param>
/// <param name="HoldColor">The key of its hold colour (<see cref="SectionColors.Keys"/>), or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Rule">Its own rule, or null.</param>
/// <param name="IsArchived">Whether it stands there no more; it can still be logged.</param>
/// <param name="IsTakenDown">Whether it was taken down: only the gym's people and whoever added it are answered it.</param>
/// <param name="AddedBy">Who added it, only somebody who shares their info in gyms; null otherwise and for the caller's own.</param>
/// <param name="AddedByMe">Whether the caller added it.</param>
/// <param name="MayTakePart">Whether the caller may log, rate, comment and add videos now.</param>
/// <param name="MayModerate">Whether the caller may delete anybody's comments and videos there.</param>
/// <param name="ShownAs">How others see the caller there: <c>MadeUp</c>, <c>Named</c> or <c>LeftOut</c>.</param>
/// <param name="Rating">The stars.</param>
/// <param name="Logs">The caller's own logs, newest first. Nobody else's are in any answer.</param>
/// <param name="MayEdit">Whether the caller may change it.</param>
/// <param name="MayGrade">Whether the caller's changes may set its grade: the people who run the gym.</param>
/// <param name="MayArchive">Whether the caller may mark it as gone.</param>
/// <param name="MayBringBack">Whether the caller may bring it back from the archive.</param>
/// <param name="GoneBySamePerson">
/// For the people who run the gym, when somebody who doesn't marked it as gone: how many are gone because of that person, this
/// one included. Else 0.
/// </param>
/// <param name="Tags">Its styles and hold types.</param>
/// <param name="MyStyles">The caller's own vote on them, or null.</param>
/// <param name="MaySayStyles">Whether the caller may vote on them now.</param>
/// <param name="Level">Its level in the gym's own grades; null while they are off.</param>
/// <param name="Levels">The levels to change it to, a retired one it still has included; null while they are off.</param>
/// <param name="Place">Its place on the gym's map as it was tapped, or null.</param>
/// <param name="HiddenStyles">The styles and hold types climbers named that the gym does not show, for the people who run it; null for anybody else.</param>
public sealed record DeviceSectionBoulderPage(
    Guid Id, Guid GymId, string GymName, Guid SectionId, string SectionName, bool IsSectionClosed, string Name, string? Grade,
    string? HoldColor, DateOnly? SetOn, string? Rule, bool IsArchived, bool IsTakenDown, string? AddedBy, bool AddedByMe,
    bool MayTakePart, bool MayModerate, string ShownAs, DeviceSectionRating Rating, IReadOnlyList<DeviceSectionLog> Logs,
    bool MayEdit, bool MayGrade, bool MayArchive, bool MayBringBack, int GoneBySamePerson,
    DeviceSectionTags? Tags = null, DeviceStyleChoice? MyStyles = null, bool MaySayStyles = false,
    BoulderLevel? Level = null, IReadOnlyList<DeviceGradeLevel>? Levels = null, SectionBoulderPlace? Place = null,
    DeviceStyleChoice? HiddenStyles = null)
{
    /// <summary>The app's shape of <paramref name="detail"/>.</summary>
    public static DeviceSectionBoulderPage From(
        SectionBoulderDetail detail, string gymName, RatingInfo rating, IReadOnlyList<DeviceSectionLog> logs) => new(
        detail.Boulder.Id, detail.GymId, gymName, detail.SectionId, detail.SectionName, detail.SectionIsArchived, detail.Boulder.Name,
        detail.Boulder.Grade, detail.Boulder.HoldColor, detail.Boulder.SetOn, detail.Boulder.Rule, detail.Boulder.IsArchived,
        detail.Boulder.IsTakenDown, detail.AddedBy, detail.AddedByReader, detail.MayTakePart, detail.MayModerate,
        detail.ReaderNaming.ToString(), new DeviceSectionRating(rating.Average, rating.Count, rating.MyRating), logs,
        detail.MayEdit, detail.MayGrade, detail.MayArchive, detail.MayBringBack, detail.GoneBySamePerson,
        DeviceSectionTags.From(detail.Boulder.Tags), detail.MyStyles is { } mine ? DeviceStyleChoice.From(mine) : null, detail.MaySayStyles,
        detail.Boulder.Level, DeviceGradeLevel.Of(detail.Levels), detail.Boulder.Place,
        detail.HiddenStyles is { } hidden ? DeviceStyleChoice.From(hidden) : null);
}
