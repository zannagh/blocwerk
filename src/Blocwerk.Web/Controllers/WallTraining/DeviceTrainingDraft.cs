// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Answer of <c>GET …/projects/{id}/draft</c>: the labels as the editor opens them.</summary>
/// <param name="Stamp">Send it back with a save; a save from another page meanwhile makes it stale.</param>
/// <param name="Detection"><c>Pending</c>, <c>Running</c>, <c>Done</c> or <c>Failed</c>.</param>
/// <param name="DetectionError">Why detection failed, when it did.</param>
/// <param name="Editable">A draft of a switched-on owner, with detection done or failed.</param>
/// <param name="CanRetry">"Detect again" is offered.</param>
/// <param name="Unchecked">The holds not checked yet, in reading order ("Next not checked").</param>
/// <param name="WholeImageChecked">The owner says every hold outside the ignore areas is labelled.</param>
/// <param name="Holds">The labelled holds.</param>
/// <param name="Areas">The areas.</param>
public sealed record DeviceTrainingDraft(
    int Stamp,
    string Detection,
    string? DetectionError,
    bool Editable,
    bool CanRetry,
    IReadOnlyList<Guid> Unchecked,
    bool WholeImageChecked,
    IReadOnlyList<DeviceTrainingHold> Holds,
    IReadOnlyList<DeviceTrainingArea> Areas)
{
    /// <summary>The service's draft.</summary>
    public static DeviceTrainingDraft From(TrainingDraft d) => new(
        d.Stamp,
        d.Detection.ToString(),
        d.DetectionError,
        d.Editable,
        d.CanRetry,
        d.Unchecked ?? [],
        d.Labels.WholeImageChecked,
        d.Labels.Holds.Select(DeviceTrainingHold.From).ToList(),
        d.Labels.Areas.Select(DeviceTrainingArea.From).ToList());
}
