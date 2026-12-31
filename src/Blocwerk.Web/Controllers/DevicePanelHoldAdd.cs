// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Controllers;

/// <summary>A hold the editor added, on the panel photo.</summary>
public sealed class DevicePanelHoldAdd
{
    /// <summary>The reason a hold with an unusable pull direction is left out.</summary>
    public const string PullWithoutDirection = "That pull direction has no direction on the photo. Draw it again.";

    /// <summary>The reason a hold with an unusable squeeze axis is left out.</summary>
    public const string SqueezeWithoutDirection = "That squeeze axis has no direction on the photo. Draw it again.";

    /// <summary>The caller's own id for the hold: the answer maps it to the saved id, and an update may name it as stackedOn.</summary>
    public Guid ClientId { get; set; }

    /// <summary>Centre across the panel photo, 0..1.</summary>
    public double X { get; set; }

    /// <summary>Centre down the panel photo, 0..1.</summary>
    public double Y { get; set; }

    /// <summary>Radius in photo widths.</summary>
    public double Radius { get; set; }

    /// <summary>The colour, if any.</summary>
    public string? Color { get; set; }

    /// <summary>Hand or Foot; left out, the service's default.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldCategory>))]
    public HoldCategory? Category { get; set; }

    /// <summary>The outline (offsets from the centre), or null for a circle.</summary>
    public List<ShapePoint>? ShapePoints { get; set; }

    /// <summary>
    /// For a smooth outline, the points the user placed, sent together with the outline: as with an update, three or more
    /// are stored and the stored outline is the curve through them. Without an outline they are ignored.
    /// </summary>
    public List<ShapePoint>? ShapeControlPoints { get; set; }

    /// <summary>The name, if any.</summary>
    public string? Name { get; set; }

    /// <summary>True for a hold on the kickboard; left out, it is not.</summary>
    public bool? IsOnKickboard { get; set; }

    /// <summary>The material, if known.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldMaterial>))]
    public HoldMaterial? Material { get; set; }

    /// <summary>The hand type, if known.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldHandType>))]
    public HoldHandType? HandType { get; set; }

    /// <summary>The direction a climber pulls on it, as an offset from the centre; null or left out, none.</summary>
    public ShapePoint? Pull { get; set; }

    /// <summary>The squeeze axis of a pinch, as an offset from the centre; null or left out, none.</summary>
    public ShapePoint? Squeeze { get; set; }

    /// <summary>
    /// The shared hold product it is; null or left out, none. A merged product's id is taken as the product it became; an id
    /// of no product stops the batch with 400.
    /// </summary>
    public Guid? ProductId { get; set; }

    /// <summary>Which hold of the product's set it is, by the set member's id; null or left out, not said.</summary>
    public Guid? SetMemberId { get; set; }

    /// <summary>How it is mounted, "Screw" and "Bolt"; null or left out, not said.</summary>
    public IReadOnlyList<string>? Mount { get; set; }

    /// <summary>
    /// The hold this one is screwed onto: a saved id, or the clientId of another added hold. Left out, the server decides:
    /// a hold that lies on a clearly larger one is put on it. A base deleted since counts as left out.
    /// </summary>
    public Guid? StackedOnHoldId { get; set; }

    /// <summary>True when the hold is on the wall itself, also where it lies on a larger one; goes before stackedOnHoldId.</summary>
    public bool Unstack { get; set; }

    /// <summary>The hold it is to sit on; null on the wall, and where the server decides.</summary>
    internal Guid? ChosenBase => Unstack ? null : StackedOnHoldId;

    /// <summary>Why the pull or the squeeze cannot be stored; null when both can.</summary>
    internal string? DirectionProblem() => DirectionProblem(Pull, Squeeze);

    /// <summary>Why <paramref name="pull"/> or <paramref name="squeeze"/> cannot be stored; null when both can.</summary>
    internal static string? DirectionProblem(ShapePoint? pull, ShapePoint? squeeze) =>
        pull is not null && !Hold.IsValidPull(pull) ? PullWithoutDirection
        : squeeze is not null && !Hold.IsValidPull(squeeze) ? SqueezeWithoutDirection
        : null;
}
