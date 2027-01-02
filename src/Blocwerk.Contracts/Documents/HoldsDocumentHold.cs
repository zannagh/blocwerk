// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Contracts.Documents;

/// <summary>One hold of a <see cref="HoldsDocument"/>: what the overlay draws it from.</summary>
/// <param name="Id">The hold.</param>
/// <param name="PanelId">Its panel; null for a legacy centre-photo or virtual hold.</param>
/// <param name="Generation">Its generation.</param>
/// <param name="X">Its normalised centre X.</param>
/// <param name="Y">Its normalised centre Y.</param>
/// <param name="Radius">Its normalised radius.</param>
/// <param name="Color">Its colour, if set.</param>
/// <param name="Category">Its category, by name.</param>
/// <param name="HandType">Its hand type, by name, if set.</param>
/// <param name="OnKickboard">True when it sits on the kickboard.</param>
/// <param name="Virtual">True for a virtual hold (no photo of its own).</param>
/// <param name="Kept">
/// True for a hold kept unconfirmed from an earlier generation (<c>KeptUnconfirmedGeneration</c> set, the Server's
/// <c>PanelHold.Kept</c>): the wall view hides it, and a boulder that uses one draws it faded and dashed.
/// </param>
/// <param name="StackedOn">The hold it is stacked on, if any.</param>
/// <param name="Shape">The outer outline as offsets from the centre, if any.</param>
/// <param name="Control">The outline's spline control points, if any.</param>
/// <param name="Holes">The outline's hole rings, if any.</param>
/// <param name="Pull">
/// The pull direction, if set: the offset from the centre to an arrow's tip, in the convention of <paramref name="Shape"/>
/// (fractions of the panel photo's width and height). It shows the direction a climber pulls on the hold (a jug's arrow
/// points down); only the direction means something, not the length.
/// </param>
/// <param name="Product">The shared hold product it is, if known: one of the document's <c>products</c>.</param>
/// <param name="Squeeze">
/// The squeeze axis of a pinch, if set: the line along which thumb and fingers press towards each other, in the convention
/// of <paramref name="Pull"/>. It has no direction (stored pointing right, or down when vertical); only the line means
/// something, not the length.
/// </param>
/// <param name="ProposedPull">The pull direction a model suggests, while nobody has set one (then <paramref name="Pull"/> is null). Only for who may edit the wall's holds; absent for everybody else, and without a suggestion. Setting a pull ends it for good, also when that pull is cleared later; a cleared or missing pull alone does not.</param>
/// <param name="SetMember">Which hold of the product's set it is, if said: one of that product's <c>set</c>.</param>
/// <param name="Mount">How it is mounted, "Screw" and "Bolt"; the product's way when it takes only one; left out when unknown.</param>
/// <param name="Turn">How the hold's 3D shape is turned on the photo, degrees counterclockwise; left out when nobody said.</param>
/// <param name="ForHand">Which hand the hold is for: "Left", "Right" or "Both"; left out when nobody said.</param>
/// <param name="UseWallArrow">True when the arrow drawn on the wall counts over the shape's; left out otherwise.</param>
public sealed record HoldsDocumentHold(
    Guid Id,
    Guid? PanelId,
    int Generation,
    double X,
    double Y,
    double Radius,
    string? Color,
    string Category,
    string? HandType,
    bool OnKickboard,
    bool Virtual,
    bool Kept,
    Guid? StackedOn,
    IReadOnlyList<DocumentPoint>? Shape,
    IReadOnlyList<DocumentPoint>? Control,
    IReadOnlyList<IReadOnlyList<DocumentPoint>>? Holes,
    DocumentPoint? Pull = null,
    Guid? Product = null,
    DocumentPoint? Squeeze = null,
    ProposedPull? ProposedPull = null,
    Guid? SetMember = null,
    IReadOnlyList<string>? Mount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Turn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ForHand = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? UseWallArrow = null);
