// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Answer of <c>GET /api/v1/me/wall-training/projects/{id}</c>: the project page's facts.</summary>
/// <param name="Id">The project.</param>
/// <param name="Title">Its name.</param>
/// <param name="State"><c>Draft</c>, <c>Confirmed</c> or <c>Withdrawn</c>.</param>
/// <param name="Detection"><c>Pending</c>, <c>Running</c>, <c>Done</c> or <c>Failed</c>.</param>
/// <param name="ImageWidth">The photo's width in pixels.</param>
/// <param name="ImageHeight">The photo's height in pixels.</param>
/// <param name="CreatedAt">When it was uploaded.</param>
/// <param name="Blurry">The photo looks blurred.</param>
/// <param name="Similar">The owner's other projects with a similar photo.</param>
/// <param name="Rights">Where the photo comes from, as stored.</param>
/// <param name="RightsMissing">What the statement still lacks before confirming; null when complete.</param>
/// <param name="Statement">The statement the owner ticks.</param>
/// <param name="OpenLicences">The licences "Open licence" offers.</param>
/// <param name="StatementVersion">The version of <paramref name="Statement"/>: send it back in <c>rights</c> when it is ticked.</param>
public sealed record DeviceTrainingProject(
    Guid Id,
    string Title,
    string State,
    string Detection,
    int ImageWidth,
    int ImageHeight,
    DateTimeOffset CreatedAt,
    bool Blurry,
    IReadOnlyList<DeviceTrainingSimilar> Similar,
    DeviceTrainingRights Rights,
    string? RightsMissing,
    string Statement,
    IReadOnlyList<string> OpenLicences,
    int StatementVersion)
{
    /// <summary>The service's detail.</summary>
    public static DeviceTrainingProject From(TrainingProjectDetail detail)
    {
        var p = detail.Project;
        var rights = TrainingRights.Of(p);
        return new(
            p.Id,
            p.Title,
            p.State.ToString(),
            p.DetectionState.ToString(),
            p.ImageWidth,
            p.ImageHeight,
            p.CreatedAt,
            detail.Blurry,
            detail.Similar.Select(s => new DeviceTrainingSimilar(s.Id, s.Title)).ToList(),
            DeviceTrainingRights.From(rights),
            rights.Missing(),
            TrainingStatement.Text,
            TrainingStatement.OpenLicences,
            TrainingStatement.Version);
    }
}
