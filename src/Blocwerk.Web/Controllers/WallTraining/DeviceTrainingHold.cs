// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>
/// One labelled hold of a training photo, as the app edits it: where and how big, its outline, colour, hand or foot,
/// material and grip, kickboard, name and arrows. <see cref="Detected"/>, <see cref="VolumeHint"/> and
/// <see cref="SaidRight"/> are read only.
/// </summary>
/// <param name="Id">The hold; the app's own new id for an added one.</param>
/// <param name="X">Centre across the photo, 0..1.</param>
/// <param name="Y">Centre down the photo, 0..1.</param>
/// <param name="Radius">Radius in photo widths.</param>
/// <param name="Shape">The outline as offsets from the centre; null for a circle.</param>
/// <param name="Color">The colour key; null when not set.</param>
/// <param name="Category"><c>Hand</c> or <c>Foot</c>.</param>
/// <param name="Material">The material, when set.</param>
/// <param name="HandType">The grip, when set.</param>
/// <param name="OnKickboard">On the kickboard.</param>
/// <param name="Name">Its name, when set.</param>
/// <param name="Detected">The detector proposed it (a person did not add it).</param>
/// <param name="VolumeHint">The detector called it a volume.</param>
/// <param name="SaidRight">
/// A person vouches for it: somebody said it is right, or, on a photo made from a wall, placed or edited it.
/// <c>right: false</c> takes that back, whichever it was. Ask about the holds in <c>unchecked</c> only.
/// </param>
public sealed record DeviceTrainingHold(
    Guid Id,
    double X,
    double Y,
    double Radius,
    List<ShapePoint>? Shape,
    string? Color,
    [property: JsonConverter(typeof(JsonStringEnumConverter<HoldCategory>))] HoldCategory Category,
    [property: JsonConverter(typeof(JsonStringEnumConverter<HoldMaterial>))] HoldMaterial? Material,
    [property: JsonConverter(typeof(JsonStringEnumConverter<HoldHandType>))] HoldHandType? HandType,
    bool OnKickboard,
    string? Name,
    bool Detected = false,
    bool VolumeHint = false,
    bool SaidRight = false)
{
    private readonly ShapePoint? pull;
    private readonly ShapePoint? squeeze;
    private readonly bool pullSent;
    private readonly bool squeezeSent;

    /// <summary>
    /// The direction a climber pulls on it, as an offset from the centre; null while nobody said one. In a save, left out
    /// keeps the stored one and an explicit null clears it. It is no word on the outline: it checks nothing.
    /// </summary>
    public ShapePoint? Pull { get => pull; init => (pull, pullSent) = (value, true); }

    /// <summary>A pinch's axis, as an offset from the centre; a and -a are the same. Left out and null as for <c>pull</c>.</summary>
    public ShapePoint? Squeeze { get => squeeze; init => (squeeze, squeezeSent) = (value, true); }

    /// <summary>The stored label, as the app reads it.</summary>
    public static DeviceTrainingHold From(TrainingHold h) => new(
        h.Id, h.X, h.Y, h.Radius, h.Shape, h.Color, h.Category, h.Material, h.HandType, h.OnKickboard, h.Name, h.Confidence > 0, h.VolumeHint,
        h.Vouched == true)
    {
        Pull = h.Pull,
        Squeeze = h.Squeeze,
    };

    /// <summary>
    /// The hold the web editor would save: the stored label (<paramref name="stored"/>, null for an added hold) with what
    /// the app edits laid over it, so what the app does not carry (holes, stacking) stays. A changed outline drops the
    /// spline points it was drawn from, which no longer match it.
    /// </summary>
    public Hold ToHold(Guid projectId, TrainingHold? stored)
    {
        var hold = stored is null ? new Hold { Id = Id, WallId = projectId } : TrainingHoldMapper.ToHold(stored, projectId);
        var reshaped = stored is not null && !SameShape(stored.Shape, Shape);
        hold.X = X;
        hold.Y = Y;
        hold.Radius = Radius;
        hold.ShapePoints = Shape?.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy }).ToList();
        hold.ShapeControlPoints = reshaped ? null : hold.ShapeControlPoints;
        hold.Color = Color;
        hold.Category = Category;
        hold.Material = Material;
        hold.HandType = HandType;
        hold.IsOnKickboard = OnKickboard;
        hold.Name = Name;
        if (pullSent)
        {
            (hold.PullDx, hold.PullDy) = (Pull?.Dx, Pull?.Dy);
        }

        if (squeezeSent)
        {
            (hold.SqueezeDx, hold.SqueezeDy) = Hold.Normalised(Squeeze?.Dx, Squeeze?.Dy);
        }

        return hold;
    }

    private static bool SameShape(List<ShapePoint>? a, List<ShapePoint>? b) =>
        (a is null && b is null)
        || (a is not null && b is not null && a.Count == b.Count && a.Zip(b).All(p => p.First.Dx == p.Second.Dx && p.First.Dy == p.Second.Dy));
}
