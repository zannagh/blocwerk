// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>An area of a training photo: a volume, a part to leave out of training, or a part whose holds were all checked.</summary>
/// <param name="Id">The area.</param>
/// <param name="Kind"><c>Volume</c>, <c>Ignore</c> or <c>Checked</c>.</param>
/// <param name="Reason">For an ignore area: <c>Other</c>, <c>Person</c>, <c>Mat</c>, <c>FarWall</c> or <c>Blurred</c>.</param>
/// <param name="Points">The outline, at least three points, in photo fractions.</param>
/// <param name="NeedsCheck">A checked area a later hold edit fell into: it counts again once checked anew.</param>
public sealed record DeviceTrainingArea(
    Guid Id,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TrainingAreaKind>))] TrainingAreaKind Kind,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TrainingIgnoreReason>))] TrainingIgnoreReason? Reason,
    IReadOnlyList<TrainingPoint> Points,
    bool NeedsCheck)
{
    /// <summary>The stored area, as the app reads it.</summary>
    public static DeviceTrainingArea From(TrainingArea a) => new(a.Id, a.Kind, a.Reason, a.Points, a.NeedsCheck);

    /// <summary>The area the service stores.</summary>
    public TrainingArea ToArea() => new()
    {
        Id = Id,
        Kind = Kind,
        Reason = Kind == TrainingAreaKind.Ignore ? Reason ?? TrainingIgnoreReason.Other : null,
        Points = [.. Points ?? []],
        NeedsCheck = NeedsCheck,
    };
}
