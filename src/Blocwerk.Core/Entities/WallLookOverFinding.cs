// <copyright file="WallLookOverFinding.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// Something an applied panel update was unsure about and nobody answered before it went live: kept with the wall so a
/// wall admin or moderator can still look it over afterwards ("Look over the wall"). Written by the promote, in its
/// transaction, as a copy of what the confirm screen's card showed (<see cref="WallUpdateException"/> rows die with
/// their staged hold) plus what only exists after the promote: the live hold the old one became.
/// <para>
/// The hold and panel ids are plain ids without foreign keys, so a hold deleted later (by an answer here, or in the
/// editor) never blocks anything; a finding whose hold is gone can only be settled. Not change-journalled.
/// </para>
/// </summary>
public class WallLookOverFinding
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WallId { get; set; }

    [ForeignKey(nameof(WallId))]
    public Wall Wall { get; set; } = null!;

    /// <summary>The update session that was promoted, when there was one.</summary>
    public Guid? SessionId { get; set; }

    /// <summary>The wall generation the update produced.</summary>
    public int Generation { get; set; }

    public LookOverFindingKind Kind { get; set; }

    /// <summary>The hold before the update (a retained row of the previous generation; its panel keeps the old photo).</summary>
    public Guid? OldHoldId { get; set; }

    /// <summary>The live hold the finding is about: what the old hold became. Null for a detection that was left out.</summary>
    public Guid? HoldId { get; set; }

    /// <summary>The new hold on the same spot, when there is one (replaced, same spot).</summary>
    public Guid? OtherHoldId { get; set; }

    /// <summary>The panel of the new generation the spot is on.</summary>
    public Guid? PanelId { get; set; }

    /// <summary>
    /// For an unsure link the update kept over a clashing one: the hold the dropped link went to. It shares one of
    /// <see cref="HoldId"/> and <see cref="OtherHoldId"/> (the one on another photo than this hold); answering "two holds"
    /// links them again.
    /// </summary>
    public Guid? DroppedLinkHoldId { get; set; }

    /// <summary>The kind of the dropped link (<see cref="DroppedLinkHoldId"/>), so linking it again keeps it.</summary>
    public HoldLinkKind? DroppedLinkKind { get; set; }

    /// <summary>The spot on that panel's photo, normalised.</summary>
    public double X { get; set; }

    /// <summary>The spot on that panel's photo, normalised.</summary>
    public double Y { get; set; }

    /// <summary>The radius to show around the spot, normalised to the photo's long side.</summary>
    public double Radius { get; set; }

    /// <summary>The 3D model the texture spot is on.</summary>
    public Guid? GeometryModelId { get; set; }

    /// <summary>The facet of <see cref="GeometryModelId"/> the spot is on.</summary>
    [MaxLength(128)]
    public string? FacetId { get; set; }

    /// <summary>Plane a of the spot, mm.</summary>
    public double? A { get; set; }

    /// <summary>Plane b of the spot, mm.</summary>
    public double? B { get; set; }

    /// <summary>Old photo against the new photo at the spot (normalised cross-correlation).</summary>
    public double? PhotoScore { get; set; }

    /// <summary>Old photo against the 3D texture at the spot.</summary>
    public double? TextureScore { get; set; }

    /// <summary>The matcher's confidence (unsure match).</summary>
    public double? Confidence { get; set; }

    /// <summary>Boulders that used the hold when the update was applied.</summary>
    public int BouldersAtApply { get; set; }

    /// <summary>
    /// The update marked <see cref="HoldId"/> for review because of this finding alone (it was not marked before), so
    /// settling the finding may clear the mark.
    /// </summary>
    public bool FlaggedHold { get; set; }

    /// <summary>
    /// The boulders this update marked for review BECAUSE <see cref="HoldId"/> was not found again: not marked before
    /// it, and given no other reason by it (no other moved or missing hold, no two holds that became one, no hold
    /// marked as changed). The only boulders an answer saying "the update was wrong about this hold" may clear again.
    /// On a <see cref="LookOverFindingKind.ReplacedByOther"/> finding: the boulders marked only because this hold was
    /// replaced, which "use the new hold" may clear. Empty for every other kind of finding; null on a finding written
    /// before this was recorded (unknown, so nothing is cleared).
    /// </summary>
    public List<Guid>? MarkedBoulderIds { get; set; }

    /// <summary>The answer took the review mark off <see cref="HoldId"/> (undoing the answer puts it back).</summary>
    public bool ClearedHoldMark { get; set; }

    /// <summary>The boulders whose review mark the answer cleared (undoing the answer marks them again).</summary>
    public List<Guid>? ClearedBoulderIds { get; set; }

    /// <summary>How many current boulders used the hold when it was answered (shown with a removal or a merge).</summary>
    public int? AnswerBoulders { get; set; }

    /// <summary>
    /// The old hold lies UNDER the new hold of <see cref="OtherHoldId"/>: its centre is inside that hold's outline
    /// (or circle). Only such a hold, and only while no boulder uses it, can be removed in bulk.
    /// </summary>
    public bool Covered { get; set; }

    /// <summary>
    /// The hold was "kept, not confirmed" when the finding was written (<see cref="Hold.KeptUnconfirmedGeneration"/>).
    /// When the hold has lost that state without an answer here, a person confirmed it in the hold editor.
    /// </summary>
    public bool HoldKept { get; set; }

    /// <summary>The answer confirmed the hold (took its kept-unconfirmed state off); undoing the answer puts it back.</summary>
    public bool ClearedKept { get; set; }

    /// <summary>Why the finding was closed without an answer here (<see cref="LookOverFindingStatus.Closed"/>).</summary>
    public LookOverCloseReason? ClosedReason { get; set; }

    /// <summary>When it was closed that way. Who did the edit that closed it is not known here.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>The detected outline of a discarded detection, as offsets from <see cref="X"/>/<see cref="Y"/> (the convention of <see cref="Hold.ShapePoints"/>).</summary>
    public List<ShapePoint>? ShapePoints { get; set; }

    /// <summary>The holes of that outline (<see cref="Hold.ShapeHoles"/>).</summary>
    public List<List<ShapePoint>>? ShapeHoles { get; set; }

    /// <summary>
    /// Why the triage discarded the detection (a <see cref="NewHoldDiscardReason"/> name); null when that was not recorded. On a
    /// <see cref="LookOverFindingKind.ScanUnsure"/> finding: the scan rule that asked (a <see cref="ScanCarry.ScanReason"/> name).
    /// </summary>
    [MaxLength(32)]
    public string? DiscardReason { get; set; }

    /// <summary>
    /// How much of a discarded detection the live holds of its photo cover, 0..1, as last worked out
    /// (<see cref="LookOver.DiscardedDetections.RefreshOverlapAsync"/>). Null on every other finding.
    /// </summary>
    public double? Overlap { get; set; }

    /// <summary>
    /// A hold the update could not find, on no boulder, whose old picture and the new photo at its spot show the same
    /// hold: same picture, hardly shifted, same colour once the light is taken out (<see cref="LookOver.UnchangedLook"/>).
    /// Such holds are asked about together, with one confirm. Null until worked out
    /// (<see cref="LookOver.UnchangedLooks.MarkAsync"/>); false when it cannot be told.
    /// </summary>
    public bool? LooksUnchanged { get; set; }

    /// <summary>An unsure match a person called a different hold; it stays open as a replaced hold.</summary>
    public bool Converted { get; set; }

    public LookOverFindingStatus Status { get; set; } = LookOverFindingStatus.Open;

    /// <summary>The answer that settled it.</summary>
    public LookOverAnswer? Answer { get; set; }

    public Guid? AnsweredByUserId { get; set; }

    public DateTimeOffset? AnsweredAt { get; set; }

    /// <summary>The change-journal batch of the merge, when the answer was <see cref="LookOverAnswer.UseNewHold"/> (undo with it).</summary>
    public Guid? MergeBatchId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
