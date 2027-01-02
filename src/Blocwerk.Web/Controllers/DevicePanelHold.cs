// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Controllers;

/// <summary>One live hold of a panel photo, with what the hold editor shows and edits.</summary>
/// <param name="Id">The hold.</param>
/// <param name="X">Centre across the panel photo, 0..1.</param>
/// <param name="Y">Centre down the panel photo, 0..1.</param>
/// <param name="Radius">Radius in photo widths.</param>
/// <param name="ShapePoints">The outline (offsets from the centre), or null for a circle.</param>
/// <param name="ShapeControlPoints">For a smooth outline, the points the user placed; null otherwise.</param>
/// <param name="ShapeHoles">The rings cut out of the outline (pockets), each as offsets from the centre, or null for none.</param>
/// <param name="Name">The hold's name, if any.</param>
/// <param name="Color">The hold's colour, if any.</param>
/// <param name="HasProposedColor">True while the colour is still the detection's proposal.</param>
/// <param name="Category">Hand or Foot.</param>
/// <param name="Material">The hold's material, if known.</param>
/// <param name="HandType">The hold's hand type, if known.</param>
/// <param name="IsOnKickboard">True for a hold on the kickboard.</param>
/// <param name="IsAutoDetected">True when the detector found it.</param>
/// <param name="Confidence">The detector's confidence.</param>
/// <param name="NeedsReview">True when the hold is marked for review, for any reason: detection, a wall update and a merge set it too.</param>
/// <param name="MarkedChanged">True when somebody marked the hold as changed, itself or on a more central photo. <c>markedUnchanged</c> takes it back.</param>
/// <param name="IsVirtual">True for a placeholder without an outline.</param>
/// <param name="StackedOnHoldId">The hold this one is screwed onto, if any.</param>
/// <param name="Revision">The hold's revision: send it back as an update's <c>expectedRevision</c>.</param>
/// <param name="Pull">The direction a climber pulls on the hold (a jug's arrow points down), or null: an arrow's tip as an offset from the centre, like the outline. An update keeps it unless it sends <c>pull</c>.</param>
/// <param name="SetMemberId">Which hold of the product's set it is, or null.</param>
/// <param name="Mount">How it is mounted, "Screw" and "Bolt", or null.</param>
/// <param name="ProductId">The shared hold product it is (see the holds document's products), or null. An update keeps it unless it sends <c>productId</c>.</param>
/// <param name="Squeeze">The squeeze axis of a pinch (thumb towards fingers, no direction), or null: like the pull, an offset from the centre. An update keeps it unless it sends <c>squeeze</c>.</param>
/// <param name="Change">What the last wall update did to the hold, or null when it stayed as it was.</param>
/// <param name="ProposedPull">The pull direction a model suggests, only while <c>pull</c> is null; absent without one. An update cannot write it. Setting a pull ends it for good, also when that pull is cleared later; a cleared or missing pull alone does not.</param>
/// <param name="Turn">How the 3D shape is turned on the photo, degrees counterclockwise; absent when nobody said.</param>
/// <param name="ForHand">Which hand the hold is for, "Left", "Right" or "Both"; absent when nobody said.</param>
/// <param name="UseWallArrow">True when the arrow drawn on the wall counts over the shape's; absent otherwise.</param>
/// <param name="Counted">What counts where that is not what is stored here; absent otherwise. <c>pull</c> and <c>squeeze</c> stay the stored ones.</param>
public sealed record DevicePanelHold(
    Guid Id,
    double X,
    double Y,
    double Radius,
    List<ShapePoint>? ShapePoints,
    List<ShapePoint>? ShapeControlPoints,
    List<List<ShapePoint>>? ShapeHoles,
    string? Name,
    string? Color,
    bool HasProposedColor,
    string Category,
    string? Material,
    string? HandType,
    bool IsOnKickboard,
    bool IsAutoDetected,
    double Confidence,
    bool NeedsReview,
    bool MarkedChanged,
    bool IsVirtual,
    Guid? StackedOnHoldId,
    int Revision,
    ShapePoint? Pull,
    Guid? ProductId,
    ShapePoint? Squeeze,
    DevicePanelHoldChange? Change,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProposedPull? ProposedPull = null,
    Guid? SetMemberId = null,
    IReadOnlyList<string>? Mount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Turn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ForHand = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? UseWallArrow = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DeviceCountedDirections? Counted = null)
{
    /// <summary>The view of <paramref name="hold"/>, with what the last wall update did to it.</summary>
    public static DevicePanelHold From(
        Hold hold, DevicePanelHoldChange? change = null, HoldProductView? product = null,
        ShapeDirection? shape = null, PhotoSize? photo = null)
    {
        var (member, mount) = HoldPlaceInProduct.Effective(product, hold.SetMemberId, hold.Mount);
        return new(
            hold.Id,
            hold.X,
            hold.Y,
            hold.Radius,
            hold.ShapePoints,
            hold.ShapeControlPoints,
            hold.ShapeHoles is { Count: > 0 } holes ? holes : null,
            hold.Name,
            hold.Color,
            hold.HasProposedColor,
            hold.Category.ToString(),
            hold.Material?.ToString(),
            hold.HandType?.ToString(),
            hold.IsOnKickboard,
            hold.IsAutoDetected,
            hold.Confidence,
            hold.NeedsReview,
            hold.IsMarkedChanged,
            hold.IsVirtual,
            hold.StackedOnHoldId,
            hold.Revision,
            hold.GetPull(),
            hold.HoldProductId,
            hold.GetSqueeze(),
            change,
            hold.GetProposedPull() is { } suggested ? ProposedPull.Of(suggested.Dx, suggested.Dy, hold.ProposedPullCertainty) : null,
            member,
            HoldMountNames.Of(mount),
            hold.TurnDeg,
            hold.ForHand == HoldForHand.NotSaid ? null : hold.ForHand.ToString(),
            hold.UseWallArrow ? true : null,
            DeviceCountedDirections.Of(hold, shape, photo));
    }
}
