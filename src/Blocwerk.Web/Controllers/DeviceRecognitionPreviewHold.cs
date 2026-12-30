// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Live;

namespace Blocwerk.Web.Controllers;

/// <summary>One hold or volume as the recognition sees it so far. It is no stored hold and has no hold id.</summary>
/// <param name="Id">Its number, the same through one attempt.</param>
/// <param name="X">Centre across the photo, 0..1.</param>
/// <param name="Y">Centre down the photo, 0..1.</param>
/// <param name="Width">The box's width as a share of the photo's width.</param>
/// <param name="Height">The box's height as a share of the photo's height.</param>
/// <param name="Volume">It looks like a volume.</param>
/// <param name="Traced">Its outline was looked for. True without a shape: none was found, it stays a circle.</param>
/// <param name="Shape">The outline as offsets from the centre, in shares of the photo's width and height; null for none (yet).</param>
/// <param name="ShapeHoles">The outline's inner rings, as the shape; null for none.</param>
/// <param name="Color">The colour key, once traced; null when it is not clear.</param>
/// <param name="ProposedPull">The pull direction a model suggests, once it has answered for this hold. Only for who may edit the holds; absent for everybody else, and until then.</param>
public sealed record DeviceRecognitionPreviewHold(
    int Id,
    double X,
    double Y,
    double Width,
    double Height,
    bool Volume,
    bool Traced,
    IReadOnlyList<ShapePoint>? Shape,
    IReadOnlyList<IReadOnlyList<ShapePoint>>? ShapeHoles,
    string? Color,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProposedPull? ProposedPull = null)
{
    internal static DeviceRecognitionPreviewHold From(RecognitionPreviewHold hold) =>
        new(
            hold.Id,
            hold.X,
            hold.Y,
            hold.Width,
            hold.Height,
            hold.Volume,
            hold.Traced,
            hold.Shape,
            hold.ShapeHoles,
            hold.Color,
            ProposedPull.Of(hold.ProposedPull?.Dx, hold.ProposedPull?.Dy, hold.ProposedPullCertainty));
}
