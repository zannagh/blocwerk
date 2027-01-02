// <copyright file="HoldEdit.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// The intended new state of one hold, as <c>IWallService.UpdateHoldAsync</c> takes it. Geometry is
/// always written; every appearance field is a <see cref="FieldUpdate{T}"/>, so "leave it alone" and
/// "clear it" are distinguishable for ALL of colour, material, hand-type, category, kickboard and
/// name — they were not, when this was a list of nullable parameters.
/// <para>
/// <see cref="FromEditorState"/> builds the payload a caller that already holds the complete hold sends;
/// a partial payload (a property stamp, say) simply omits the fields it does not carry.
/// </para>
/// </summary>
public sealed record HoldEdit
{
    /// <summary>Normalized X of the hold's centre. Always written.</summary>
    public required double X { get; init; }

    /// <summary>Normalized Y of the hold's centre. Always written.</summary>
    public required double Y { get; init; }

    /// <summary>Normalized radius. Always written.</summary>
    public required double Radius { get; init; }

    /// <summary>The hold's colour, or a <c>Set(null)</c> to clear it.</summary>
    public FieldUpdate<string?> Color { get; init; }

    /// <summary>
    /// True when <see cref="Color"/> is sent only because the caller sends the whole hold, and the hold's colour is
    /// still the detection's proposal (<see cref="Hold.HasProposedColor"/>): the proposal then stays a proposal. False
    /// (the default) means a person chose or confirmed the colour.
    /// </summary>
    public bool ColorStillProposed { get; init; }

    /// <summary>The hold's material, or a <c>Set(null)</c> to clear it.</summary>
    public FieldUpdate<HoldMaterial?> Material { get; init; }

    /// <summary>The hold's hand type, or a <c>Set(null)</c> to clear it.</summary>
    public FieldUpdate<HoldHandType?> HandType { get; init; }

    /// <summary>The hold's category. Non-nullable on the entity, so there is nothing to clear to.</summary>
    public FieldUpdate<HoldCategory> Category { get; init; }

    /// <summary>Whether the hold sits on the kickboard.</summary>
    public FieldUpdate<bool> IsOnKickboard { get; init; }

    /// <summary>The traced outline, or a <c>Set(null)</c> to drop it back to the plain circle.</summary>
    public FieldUpdate<List<ShapePoint>?> ShapePoints { get; init; }

    /// <summary>
    /// The control points of a smooth outline, sent together with <see cref="ShapePoints"/>: the stored
    /// outline is then the curve through them. Null with a written outline means a plain polygon; ignored
    /// when the outline is not written.
    /// </summary>
    public List<ShapePoint>? ShapeControlPoints { get; init; }

    /// <summary>The hold's name, or a <c>Set(null)</c> to clear it.</summary>
    public FieldUpdate<string?> Name { get; init; }

    /// <summary>
    /// The hold this one sits on (<see cref="Hold.StackedOnHoldId"/>), or a <c>Set(null)</c> to put it back on the
    /// wall. Refused for a base on another photo or one that sits on this hold itself.
    /// </summary>
    public FieldUpdate<Guid?> StackedOn { get; init; }

    /// <summary>
    /// The pull direction (<see cref="Hold.GetPull"/>), or a <c>Set(null)</c> to clear it. Left out by every caller that
    /// does not know it (the app's panel editor), so it is kept there.
    /// </summary>
    public FieldUpdate<ShapePoint?> Pull { get; init; }

    /// <summary>
    /// True when <see cref="Pull"/> is the model's suggestion (<see cref="Hold.GetProposedPull"/>), kept as it is: written only
    /// while the hold still has a suggestion, so a caller that is behind does not put a guess over what somebody set.
    /// </summary>
    public bool PullWasSuggested { get; init; }

    /// <summary>
    /// True to end the model's suggestion without setting a direction. A null <see cref="Pull"/> does not say that: it is also
    /// what a caller sends that knows nothing of a suggestion.
    /// </summary>
    public bool DropProposedPull { get; init; }

    /// <summary>
    /// The shared product (<see cref="Hold.HoldProductId"/>), or a <c>Set(null)</c> to clear it. A merged product's old id
    /// is taken as the product it became. Left out by every caller that does not know it, so it is kept there.
    /// </summary>
    public FieldUpdate<Guid?> Product { get; init; }

    /// <summary>Which hold of the product's set it is (<see cref="Hold.SetMemberId"/>). Left out, it is kept.</summary>
    public FieldUpdate<Guid?> SetMember { get; init; }

    /// <summary>How it is mounted (<see cref="Hold.Mount"/>). Left out, it is kept.</summary>
    public FieldUpdate<HoldMounts?> Mount { get; init; }

    /// <summary>
    /// The squeeze axis (<see cref="Hold.GetSqueeze"/>), in either direction, or a <c>Set(null)</c> to clear it. Left out by
    /// every caller that does not know it (the app's panel editor), so it is kept there.
    /// </summary>
    public FieldUpdate<ShapePoint?> Squeeze { get; init; }

    /// <summary>
    /// How the hold's shape is turned on the photo (<see cref="Hold.TurnDeg"/>), or a <c>Set(null)</c> to forget it. Left
    /// out, it is kept, unless the edit chooses another product or set hold.
    /// </summary>
    public FieldUpdate<double?> Turn { get; init; }

    /// <summary>Which hand it is for (<see cref="Hold.ForHand"/>). Left out, it is kept.</summary>
    public FieldUpdate<HoldForHand> ForHand { get; init; }

    /// <summary>Whether the arrow drawn on the wall counts (<see cref="Hold.UseWallArrow"/>). Left out, it is kept.</summary>
    public FieldUpdate<bool> UseWallArrow { get; init; }

    /// <summary>
    /// Whether a move retires the boulders that use this hold. Big-wall panel edits pass false,
    /// because parallax between two panel photos moves a hold without anything having changed.
    /// </summary>
    public bool FlagBouldersOnMove { get; init; } = true;

    /// <summary>
    /// True to keep the hold's position and size: <see cref="X"/>, <see cref="Y"/> and <see cref="Radius"/> are then
    /// ignored (a client that sent only some fields of the hold).
    /// </summary>
    public bool KeepGeometry { get; init; }

    /// <summary>
    /// The <see cref="Hold.Revision"/> the edit was made on, or null to write whatever the hold is now. When the hold has
    /// moved on and the edit would change it, nothing is written (<see cref="HoldRevisionConflictException"/>); an edit
    /// that changes nothing (a resend of one that landed) is done.
    /// </summary>
    public int? ExpectedRevision { get; init; }

    /// <summary>
    /// The payload the wall editors' batch savers send. They hold the hold's whole state, so colour,
    /// material, hand-type, category and kickboard are written outright — a null among them clears,
    /// which is what "the editor shows no colour" must mean.
    /// <para>
    /// Shape and name stay conditional on purpose: the editors send null for them to mean "I have
    /// nothing to say about this one", never "erase it". That was the old parameter list's reading of
    /// them too, and it is the behaviour those savers still rely on. The one exception is
    /// <c>resetToCircle</c>: the editor's "Reset shape to circle" says "erase the outline" outright.
    /// </para>
    /// </summary>
    public static HoldEdit FromEditorState(
        double x,
        double y,
        double radius,
        string? color,
        HoldCategory category,
        bool isOnKickboard,
        List<ShapePoint>? shapePoints,
        string? name,
        HoldMaterial? material,
        HoldHandType? handType,
        bool flagBouldersOnMove = true,
        bool colorStillProposed = false,
        bool resetToCircle = false,
        List<ShapePoint>? shapeControlPoints = null,
        FieldUpdate<Guid?> stackedOn = default,
        FieldUpdate<ShapePoint?> pull = default,
        FieldUpdate<Guid?> product = default,
        FieldUpdate<ShapePoint?> squeeze = default) => new()
        {
            Squeeze = squeeze,
            StackedOn = stackedOn,
            Pull = pull,
            Product = product,
            ShapeControlPoints = shapePoints is null ? null : shapeControlPoints,
            ColorStillProposed = colorStillProposed,
            X = x,
            Y = y,
            Radius = radius,
            Color = FieldUpdate<string?>.Set(color),
            Category = FieldUpdate<HoldCategory>.Set(category),
            IsOnKickboard = FieldUpdate<bool>.Set(isOnKickboard),
            ShapePoints = shapePoints is null && !resetToCircle ? FieldUpdate<List<ShapePoint>?>.Keep : FieldUpdate<List<ShapePoint>?>.Set(shapePoints),
            Name = name is null ? FieldUpdate<string?>.Keep : FieldUpdate<string?>.Set(name),
            Material = FieldUpdate<HoldMaterial?>.Set(material),
            HandType = FieldUpdate<HoldHandType?>.Set(handType),
            FlagBouldersOnMove = flagBouldersOnMove,
        };
}
