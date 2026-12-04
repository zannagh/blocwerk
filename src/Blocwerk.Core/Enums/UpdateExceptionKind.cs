// <copyright file="UpdateExceptionKind.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Enums;

/// <summary>Why a hold of a panel update needs a look on the confirm screen (<see cref="Entities.WallUpdateException"/>).</summary>
public enum UpdateExceptionKind
{
    /// <summary>An old hold not found again, where both the new photo and this visit's 3D model show bare wall.</summary>
    PossiblyRemoved = 0,

    /// <summary>An old hold carried onto a new detection the matcher was unsure about.</summary>
    LowConfidenceMatch = 1,

    /// <summary>A new detection the photo check leaves out, while this visit's 3D model sees a hold there.</summary>
    ConflictingNew = 2,

    /// <summary>
    /// A hand-placed or virtual old hold that was merged onto the one new detection at its spot: the old hold keeps its
    /// identity, boulders and flags and takes the detection's position, outline and size. Rejecting the card undoes it.
    /// </summary>
    MatchedToHandPlaced = 3,

    /// <summary>
    /// A hand-placed or virtual old hold that several detections compete for, or a detection that overlaps several of
    /// them: not merged automatically, a person decides.
    /// </summary>
    HandPlacedAmbiguous = 4,

    /// <summary>
    /// An old hold whose spot now shows a different hold: it is not carried onto that detection (which becomes a new
    /// hold) but kept where it was, and its boulders are marked for review. Answered like a possibly removed hold.
    /// </summary>
    ReplacedByOther = 5,

    /// <summary>
    /// An old hold a scan update is not sure about, with its guess (if any) which new hold it is. Nothing is linked and
    /// nothing is asked before the update is applied: the old hold stays as it was and the look-over asks afterwards.
    /// </summary>
    ScanLinkProposal = 6,
}
