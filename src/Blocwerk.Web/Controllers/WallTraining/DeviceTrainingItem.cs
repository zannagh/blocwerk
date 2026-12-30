// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>One training project in the owner's list.</summary>
/// <param name="Id">The project.</param>
/// <param name="Title">Its name.</param>
/// <param name="State"><c>Draft</c>, <c>Confirmed</c> or <c>Withdrawn</c>.</param>
/// <param name="Detection"><c>Pending</c>, <c>Running</c>, <c>Done</c> or <c>Failed</c>.</param>
/// <param name="CreatedAt">When it was uploaded.</param>
/// <param name="StoredBytes">What its files take.</param>
/// <param name="Stage">
/// What became of it: <c>NotFinished</c>, <c>Waiting</c>, <c>Approved</c>, <c>Used</c>, <c>NotUsed</c> or <c>TakenBack</c>.
/// </param>
/// <param name="Note">
/// What the stage leaves out, or null: <c>ChangesNotSent</c>, <c>NewerWaits</c>, <c>NewerNotTaken</c>, <c>LeftOutNow</c> or
/// <c>LeftOutNowNewerWaits</c>.
/// </param>
/// <param name="Reason">
/// Why the newest version was kept out, or null: <c>Blurred</c>, <c>OutlinesDoNotFit</c>, <c>PersonVisible</c>,
/// <c>RightsUnclear</c> or <c>NoClimbingWall</c>.
/// </param>
public sealed record DeviceTrainingItem(
    Guid Id,
    string Title,
    string State,
    string Detection,
    DateTimeOffset CreatedAt,
    long StoredBytes,
    string? Stage = null,
    string? Note = null,
    string? Reason = null)
{
    /// <summary>The service's list entry.</summary>
    public static DeviceTrainingItem From(TrainingProjectItem item) => new(
        item.Id,
        item.Title,
        item.State.ToString(),
        item.Detection.ToString(),
        item.CreatedAt,
        item.StoredBytes,
        item.Stage?.ToString(),
        item.Note == TrainingPhotoNote.None ? null : item.Note.ToString(),
        item.Reason?.ToString());
}
