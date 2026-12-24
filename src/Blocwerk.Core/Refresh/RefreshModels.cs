// <copyright file="RefreshModels.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Refresh;

/// <summary>How sure the sorter is that a photo is the new photo of a panel.</summary>
public enum PanelPickConfidence
{
    /// <summary>No photo matches well enough: the panel keeps its current photo unless the user picks one.</summary>
    None = 0,

    /// <summary>Likely, but a close runner-up or partial coverage: shown as "Check this match".</summary>
    Medium = 1,

    /// <summary>Covers the panel, frontal, clearly better than any other photo.</summary>
    High = 2,
}

/// <summary>One uploaded photo's fit for one panel.</summary>
/// <param name="PhotoId">The capture photo.</param>
/// <param name="Score">0..1, higher is better.</param>
/// <param name="Coverage">Share of the current panel photo the photo shows (0..1).</param>
/// <param name="Frontal">1 when it is taken from the same angle as the current photo, towards 0 when skewed.</param>
public sealed record PanelPhotoCandidate(Guid PhotoId, double Score, double Coverage, double Frontal);

/// <summary>The photo chosen for one panel, with the runners-up.</summary>
public sealed record PanelPick(
    int Col,
    int Row,
    Guid? PhotoId,
    PanelPickConfidence Confidence,
    IReadOnlyList<PanelPhotoCandidate> Candidates,
    Guid? PanelId = null);

/// <summary>What happened to one timeline step.</summary>
public enum RefreshStepState
{
    Pending = 0,
    Running = 1,
    Done = 2,
    Skipped = 3,
    Failed = 4,
    Waiting = 5,
}

/// <summary>One line of the progress timeline.</summary>
public sealed record RefreshStep(string Key, string Title, RefreshStepState State, string? Detail = null);

/// <summary>An uploaded video, kept until it is handed to the capture.</summary>
public sealed record RefreshVideo(string StoredName, string? FileName, long SizeBytes);

/// <summary>What the confirm screen shows before the panel update is applied.</summary>
/// <param name="Refound">Old holds found again on the new photos.</param>
/// <param name="KeptInPlace">Old holds not found again, kept where they were.</param>
/// <param name="PossiblyMoved">"This hold may have moved" suggestions, not applied in the quick review.</param>
/// <param name="NewHolds">New holds that will be added.</param>
/// <param name="DroppedDetections">Detections left out (on a marker, outside the old photo, unchanged).</param>
/// <param name="Removed">Old holds that will be removed.</param>
/// <param name="OverlapLinks">Holds linked across neighbouring panels (matches of 90 % or more).</param>
/// <param name="OverlapsLeftOut">Overlap suggestions below 90 %, left unlinked.</param>
/// <param name="BouldersOnKeptHolds">
/// Boulders using a hold that was not found again. Most of them stay exactly as they are (the hold is kept in place), so
/// this is not the number of boulders the update changes: that is <paramref name="BouldersChanging"/>.
/// </param>
/// <param name="Panels">The panels that get a new photo, named for people ("Centre panel", "Right panel").</param>
/// <param name="DroppedByThe3DModel">Of the left-out detections: those the 3D model shows as an existing hold or off the wall.</param>
/// <param name="NewSeenIn3D">Of the new holds: those the 3D model of this visit also sees.</param>
/// <param name="CheckedWithModelId">This visit's 3D model, when the check used it successfully (null: checked without it).</param>
/// <param name="Attempted3DModelId">This visit's 3D model once a check with it was tried (worked, failed, or kept the user's choices).</param>
/// <param name="DecisionsRecordedAt">
/// The update session's stamp as committed with the quick review's decisions; a later write is the user's own.
/// </param>
/// <param name="DecisionsVersion">
/// The fingerprint of what this summary describes (<see cref="RefreshDecisions"/>); Apply promotes only that.
/// </param>
/// <param name="EditedInFullReview">The summary includes choices made in the full review.</param>
/// <param name="PossiblyRemovedHolds">
/// Of the old holds not found again: those where the new photo and this visit's 3D texture show bare wall (kept unless
/// a person removes them).
/// </param>
/// <param name="ChecksOpen">Confirm-screen cards nobody answered yet.</param>
/// <param name="AnsweredAt">
/// The update session's stamp when this summary was made again after answers on the confirm screen; session writes up
/// to it are those answers, not changes made in the full review.
/// </param>
/// <param name="MovedHolds">The carried holds that physically moved, with their boulders.</param>
/// <param name="ReplacedHolds">
/// Old holds whose spot shows another hold now: not carried onto it (it is a new hold) but kept where they were.
/// </param>
/// <param name="NotFoundOnBoulders">
/// Old holds used by a boulder that were not found again and do not show at their spot any more (the replaced ones
/// included): they stay on their boulders, which are marked for review. The length of <paramref name="NotFoundHolds"/>.
/// </param>
/// <param name="BouldersMarkedNotFound">The boulders those holds mark for review.</param>
/// <param name="NotFoundHolds">Those holds, each with why and with its boulders: the list to work through after the update.</param>
/// <param name="FullRevision">Set when the wall is started over (it was fully reset): what that does instead of carrying holds.</param>
/// <param name="BouldersChanging">
/// Boulders whose holds really change: one of their holds is removed, replaced by another hold, moved, or not found
/// again and marked for review. Shown as "boulders affected".
/// </param>
/// <param name="BouldersToArchive">
/// The published boulders Apply puts in the archive because a hold of theirs is removed ("gone"), kept on the old holds
/// as history; each distinct, by name. After Apply each can be revised back onto the wall.
/// </param>
/// <param name="SeenAtSpot">
/// The old holds the same-spot rule keeps without a question, as the match found them: the review leaves them out of
/// "not found". Kept with the summary so the review reads the same set whether or not the match is still in memory.
/// </param>
/// <param name="DraftsToArchive">Drafts that go to the archive the same way; counted, never named (they are not public).</param>
/// <param name="AppliedByItself">
/// A new wall's first scan: the run went on to Applying without a person. Taken off again when it could not be applied, so a
/// person's Apply afterwards is a person's, and nothing is tried by itself twice.
/// </param>
public sealed record RefreshSummary(
    int Refound,
    int KeptInPlace,
    int PossiblyMoved,
    int NewHolds,
    int DroppedDetections,
    int Removed,
    int OverlapLinks,
    int OverlapsLeftOut,
    int BouldersOnKeptHolds,
    IReadOnlyList<string> Panels,
    int DroppedByThe3DModel = 0,
    int NewSeenIn3D = 0,
    Guid? CheckedWithModelId = null,
    Guid? Attempted3DModelId = null,
    DateTimeOffset? DecisionsRecordedAt = null,
    string? DecisionsVersion = null,
    bool EditedInFullReview = false,
    int PossiblyRemovedHolds = 0,
    int ChecksOpen = 0,
    DateTimeOffset? AnsweredAt = null,
    IReadOnlyList<MovedHoldLine>? MovedHolds = null,
    int ReplacedHolds = 0,
    int NotFoundOnBoulders = 0,
    int BouldersMarkedNotFound = 0,
    IReadOnlyList<NotFoundHoldLine>? NotFoundHolds = null,
    RefreshFullRevision? FullRevision = null,
    int BouldersChanging = 0,
    IReadOnlyList<BoulderRef>? BouldersToArchive = null,
    int DraftsToArchive = 0,
    IReadOnlyList<Guid>? SeenAtSpot = null,
    bool AppliedByItself = false);

/// <summary>What a full revision (the wall was fully reset) does when it is applied; the carry counts are all zero then.</summary>
/// <param name="Panels">The holds detected on each new panel photo.</param>
/// <param name="HoldsCreated">The new holds the update creates (detections minus the ones left out).</param>
/// <param name="OldHoldsRetired">The wall's current holds: none is carried over, all stay as history only.</param>
/// <param name="BouldersArchived">The names of the boulders that are archived (every boulder not archived yet).</param>
public sealed record RefreshFullRevision(
    IReadOnlyList<RevisionPanelLine> Panels,
    int HoldsCreated,
    int OldHoldsRetired,
    IReadOnlyList<string> BouldersArchived);

/// <summary>One new panel photo of a full revision.</summary>
/// <param name="Panel">The panel, named for people.</param>
/// <param name="Detected">The holds detected on its new photo.</param>
public sealed record RevisionPanelLine(string Panel, int Detected);

/// <summary>What starting over would replace, for the question before a full revision is started.</summary>
/// <param name="WallName">The wall's name (typed to confirm).</param>
/// <param name="Holds">The wall's current holds.</param>
/// <param name="Boulders">The boulders that would be archived.</param>
public sealed record RefreshRevisionPreview(string WallName, int Holds, int Boulders);

/// <summary>A hold on a boulder that was not found again, as the confirm screen lists it.</summary>
/// <param name="OldHoldId">The hold before the update (it is kept; its copy on the new photo gets a new id).</param>
/// <param name="HoldName">Its name, else its colour, when it has one.</param>
/// <param name="Outcome">Not found again, or replaced by another hold.</param>
/// <param name="Text">Plain language: "not found again on the new photo" or "another hold is here now".</param>
/// <param name="Boulders">The boulders that use it; each is marked for review.</param>
public sealed record NotFoundHoldLine(
    Guid OldHoldId,
    string? HoldName,
    Enums.HoldMoveOutcome Outcome,
    string Text,
    IReadOnlyList<string> Boulders);

/// <summary>A hold that physically moved, as the confirm screen lists it.</summary>
/// <param name="OldHoldId">The hold before.</param>
/// <param name="NewHoldId">The hold after.</param>
/// <param name="HoldName">Its name, when it has one.</param>
/// <param name="DistanceMm">How far it moved.</param>
/// <param name="Source">3D or photo estimate.</param>
/// <param name="Outcome">Kept on its boulders or removed from them.</param>
/// <param name="Text">Plain language, for example "moved 6 cm, kept".</param>
/// <param name="Boulders">The boulders that use it.</param>
/// <param name="RotationDeg">How far it turned, when measured.</param>
public sealed record MovedHoldLine(
    Guid OldHoldId,
    Guid NewHoldId,
    string? HoldName,
    double DistanceMm,
    Enums.HoldMoveSource Source,
    Enums.HoldMoveOutcome Outcome,
    string Text,
    IReadOnlyList<string> Boulders,
    double? RotationDeg = null);

/// <summary>An uploaded file, as the drop zone lists it.</summary>
public sealed record RefreshFile(Guid? PhotoId, string? FileName, bool IsVideo, string? Problem);

/// <summary>What an applied update left for the wall look-over, on a finished run while the wall is flagged.</summary>
/// <param name="PendingSince">Since when the wall waits for a look-over.</param>
/// <param name="OpenFindings">Findings nobody answered yet.</param>
public sealed record RefreshLookOver(DateTimeOffset PendingSince, int OpenFindings);

/// <summary>Everything the "Update wall" page shows. <c>VideosAccepted</c>: a video would be used (3D and its photo-real view are set up here), so the page sends them. <c>UncheckedModel</c>: this update waits on a new wall whose 3D model nobody confirmed.</summary>
public sealed record WallRefreshView(
    Guid Id,
    Guid WallId,
    WallRefreshStatus Status,
    IReadOnlyList<CapturePhotoResult> Photos,
    IReadOnlyList<RefreshVideo> Videos,
    IReadOnlyList<PanelPick> Picks,
    IReadOnlyList<RefreshStep> Steps,
    RefreshSummary? Summary,
    WallCaptureSummary? Capture,
    bool CaptureAvailable,
    string? Error,
    DateTimeOffset CreatedAt,
    Guid? CaptureId = null,
    Guid? UpdateSessionId = null,
    bool Check3DPending = false,
    bool HasActiveModel = false,
    bool SummaryUpdating = false,
    RefreshLookOver? LookOver = null,
    bool FullRevision = false,
    RefreshRevisionPreview? Revision = null,
    bool VideosAccepted = false,
    LookOver.WallUncheckedModel? UncheckedModel = null)
{
    public bool IsWorking => Status is WallRefreshStatus.Sorting or WallRefreshStatus.Running or WallRefreshStatus.Applying;
}
