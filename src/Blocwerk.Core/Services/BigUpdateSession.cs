using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// The reviewable state of an in-flight big-wall update: the old→new-centre carryover proposals,
/// the old holds with no match (removal candidates), the staged centre holds with no old match
/// (genuinely new holds), and the overlap proposals for every non-centre panel. All ids are real
/// <see cref="Blocwerk.Core.Entities.Hold"/> / <see cref="Blocwerk.Core.Entities.WallPanel"/> ids.
/// </summary>
/// <param name="WallId">The wall being updated.</param>
/// <param name="CenterPanelId">The staged centre panel (0,0).</param>
/// <param name="Carryover">Old live hold → staged new-centre hold match proposals.</param>
/// <param name="RemovedCandidateHoldIds">Old live holds the matcher found no new-centre twin for.</param>
/// <param name="NewCenterHoldIds">Staged centre holds the matcher found no old twin for.</param>
/// <param name="Neighbours">Per non-centre panel, its overlap proposals against the centre.</param>
/// <param name="AutoMatchStatus">
/// Whether the optional OpenCV carryover auto-matching pass ran, could not load, or failed. The
/// session is fully populated regardless (carry-all needs no matcher); this drives the review banner.
/// </param>
/// <param name="AutoMatchMessage">Optional detail for a non-<see cref="Enums.AutoMatchStatus.Ok"/> status, only if it was written for people (<see cref="WrittenForPeople"/>).</param>
/// <param name="CarriedWarpPositions">
/// The matcher's warp-predicted new-image position (new-image normalized) for each old hold that got
/// NO carryover proposal. Promote clones those unmatched carried holds at the warped position instead
/// of their stale old coordinates, so a hand-placed hold YOLO never detects still lands on its real
/// hold and its boulder does not need revision. Empty when the matcher did not run.
/// </param>
/// <param name="CarriedWarpShapes">
/// The matcher's warp-predicted new-image OUTLINE (new-image normalized, absolute vertices) for each old
/// hold that HAD a custom polygon and the field could warp — for MATCHED holds too, since a detection
/// never carries the hand-drawn outline. Promote sets the successor's <see cref="Blocwerk.Core.Entities.Hold.ShapePoints"/>
/// to this warped polygon so a custom shape (e.g. a triangular volume) lands correctly on the new photo.
/// Empty when the matcher did not run or no hold had a custom shape.
/// </param>
/// <param name="CarriedPanels">
/// Per RE-PHOTOGRAPHED panel, the old live holds the carryover matcher ran against on that panel — after the
/// updated-panel scope and the crash-mat false-positive drop. Hold coordinates are PANEL-normalized, so a
/// review pane may only ever draw the set belonging to the panel whose photo it is showing. Exposed (rather
/// than re-derived in the UI from a wall-wide read) so the review can never drift from the matcher and the
/// promote again. Cross-generation carryover is per panel throughout — the centre is just the panel the
/// review currently displays. Null on the pre-match staged session.
/// </param>
/// <param name="CarriedOldHoldIds">
/// Every old live hold the promote will carry, flattened across <see cref="CarriedPanels"/>. The review seeds
/// a decision for each of these (so a hold on a panel it does not currently display keeps the matcher's
/// same-panel twin and promotes in place instead of cloning a duplicate alongside it). Null on the pre-match
/// staged session.
/// </param>
/// <param name="SuggestedNewDiscards">
/// Unpaired staged detections (any re-photographed panel) the review discards by default, with why: on a
/// printed marker, outside what the old photo covered, unchanged since the old photo, or (with the wall's 3D model) an existing
/// hold's spot or off the wall. Null before matching.
/// </param>
/// <param name="SeenIn3DHoldIds">Kept unpaired detections the 3D model of this visit also sees as a hold not yet in the app. Null without 3D.</param>
/// <param name="Evidence3DModelId">The 3D model the triage matched at least one new photo to; null when it ran without 3D.</param>
/// <param name="PossiblyRemoved">Old holds not found again where the new photo and this visit's 3D texture show bare wall. Null without 3D.</param>
/// <param name="ConflictingNew">Detections the triage discards although this visit's 3D model sees a hold there. Null without 3D.</param>
/// <param name="HandPlacedMerges">
/// Hand-placed or virtual old holds merged onto the one detection at their spot (already in <paramref name="Carryover"/>).
/// </param>
/// <param name="HandPlacedAmbiguous">Hand-placed or virtual old holds whose spot is contested; not merged, a person decides.</param>
/// <param name="Looks">
/// Matched pairs whose detection does not clearly look like the old hold (<see cref="HoldLookCheck"/>): unsure ones are
/// still in <paramref name="Carryover"/>, replaced ones are not (the old hold is in <paramref name="RemovedCandidateHoldIds"/>,
/// the detection is a new hold). Null before matching.
/// </param>
/// <param name="NotFoundAgain">
/// Old holds without a twin whose boulders are marked for review at the promote, with why: another hold sits there now,
/// or the spot no longer shows the hold. Holds that are demonstrably still there are not in it. Null before matching.
/// </param>
/// <param name="FullRevision">
/// The wall starts over (<see cref="Entities.WallUpdateSession.FullRevision"/>) or gets its first photos: the quick review
/// links every overlap pair, the unsure ones to be asked about in the look-over, because every centre hold is new and none
/// of its twins may be lost.
/// </param>
/// <param name="ScanProposals">
/// A scan update: the pairs something speaks against, taken apart and asked about. Null for a photo update.
/// </param>
/// <param name="Diagnostics">What the matching weighed, when update diagnostics are on (<see cref="Refresh.Diagnostics.UpdateDiagnosticsSettings"/>).</param>
/// <param name="SeenAtSpot">Old holds kept in place because they were seen at their spot with no detection there (<see cref="SameSpotRule"/>).</param>
public record BigUpdateSession(
    Guid WallId,
    Guid CenterPanelId,
    List<CarryoverProposal> Carryover,
    List<Guid> RemovedCandidateHoldIds,
    List<Guid> NewCenterHoldIds,
    List<NeighbourOverlap> Neighbours,
    AutoMatchStatus AutoMatchStatus = AutoMatchStatus.Ok,
    string? AutoMatchMessage = null,
    IReadOnlyDictionary<Guid, HoldPositionNorm>? CarriedWarpPositions = null,
    IReadOnlyDictionary<Guid, IReadOnlyList<HoldPositionNorm>>? CarriedWarpShapes = null,
    IReadOnlyList<CarriedPanelOldHolds>? CarriedPanels = null,
    IReadOnlyList<Guid>? CarriedOldHoldIds = null,
    IReadOnlyDictionary<Guid, NewHoldDiscardReason>? SuggestedNewDiscards = null,
    IReadOnlyList<Guid>? SeenIn3DHoldIds = null,
    Guid? Evidence3DModelId = null,
    IReadOnlyList<PossiblyRemovedHold>? PossiblyRemoved = null,
    IReadOnlyList<ConflictingNewHold>? ConflictingNew = null,
    IReadOnlyList<HandPlacedMerge>? HandPlacedMerges = null,
    IReadOnlyList<HandPlacedAmbiguity>? HandPlacedAmbiguous = null,
    IReadOnlyList<HoldLookFinding>? Looks = null,
    IReadOnlyDictionary<Guid, HoldMoveOutcome>? NotFoundAgain = null,
    bool FullRevision = false,
    IReadOnlyList<ScanCarry.ScanProposal>? ScanProposals = null,
    Refresh.Diagnostics.UpdateDiagnostics? Diagnostics = null,
    IReadOnlyList<Guid>? SeenAtSpot = null);
