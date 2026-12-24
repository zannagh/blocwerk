namespace Blocwerk.Core.Services;

/// <summary>
/// The "big wall update" lifecycle: replacing a wall's photo with a fresh multi-image capture while
/// carrying the old, curated holds over onto the new centre photo so their boulders survive, and
/// linking the overlaps between the new panels. Stage → Resume (match) → Promote / Discard. Every mutation
/// is gated by <see cref="WallAdminGuard"/>.
/// </summary>
public interface IWallBigUpdateService
{
    /// <summary>
    /// Begins an update: stages
    /// a centre panel plus one panel per neighbour photo and detects holds on each — and stops there.
    /// NO matching runs yet: the returned session is the pre-match staged state (centre + neighbour
    /// panel ids, no proposals), so the user can correct the detection first; <see cref="ResumeAsync"/>
    /// then runs the matcher over the corrected rows. The staged set must be closed toward the centre
    /// (0,0) — a non-centre panel may only be re-photographed together with the panel one step toward
    /// the centre (center-first, decision D-D) — which also means a valid update always includes the centre.
    /// <para>
    /// REFUSES when the wall already has an OPEN <see cref="Entities.WallUpdateSession"/>, throwing a
    /// <see cref="WallUpdateSessionConflictException"/> that names who started it and when — the caller
    /// is expected to offer resume-or-discard. Pass <paramref name="takeOverExisting"/> only once the
    /// user has explicitly chosen to throw that work away; the superseded session is then marked
    /// discarded and its change-journal batch sealed. Staged residue with NO session row (an update from
    /// before sessions existed) is still cleared unconditionally, as the old idempotent restart did.
    /// </para>
    /// </summary>
    /// <param name="wallId">The wall to update.</param>
    /// <param name="photos">The fresh capture, one photo per grid position.</param>
    /// <param name="takeOverExisting">
    /// True to abandon another admin's in-flight update and start fresh. Default false: refuse.
    /// </param>
    /// <param name="fullRevision">
    /// The wall was fully reset: nothing is matched or carried over, every detection becomes a new hold and every boulder
    /// is archived at the promote. Needs a new photo for every panel of the wall. Default false.
    /// </param>
    Task<BigUpdateSession> StageAsync(
        Guid wallId, IReadOnlyList<BigUpdatePhoto> photos, bool takeOverExisting = false, bool fullRevision = false);

    /// <summary>
    /// Like <see cref="StageAsync"/> for photos that come with a 3D scan of the wall: they know where they are on the 3D model
    /// (<see cref="BigUpdatePhoto.Locate"/>). Only with the wall's scan setting on, with the wall's active model, and with
    /// a photo for every live panel. <see cref="ResumeAsync"/> matches as usual and then takes apart the pairs that colour,
    /// size or the place on the wall speaks against.
    /// </summary>
    /// <param name="wallId">The wall to update.</param>
    /// <param name="panels">The scan's panels.</param>
    /// <param name="modelId">The wall model the scan was processed with.</param>
    Task<BigUpdateSession> StageScanAsync(Guid wallId, IReadOnlyList<BigUpdatePhoto> panels, Guid modelId);

    /// <summary>
    /// The pre-match staged state of an in-flight update, read back from the DB without detecting or
    /// matching anything: the staged centre plus every staged neighbour panel, with no proposals.
    /// Throws when no update is staged, so it doubles as the cheap "is an update in flight?" probe.
    /// </summary>
    Task<BigUpdateSession> GetStagedAsync(Guid wallId);

    /// <summary>
    /// Runs the matching over the already-persisted staged panels and holds (no new detection): the
    /// old-vs-centre carryover and the neighbour overlaps. Called once after staging to move from the
    /// pre-match review into the carryover review, and again to pick up an interrupted update — both
    /// see whatever hold corrections have been made since. Throws when no update is staged.
    /// <para>
    /// A RESUMED run therefore matches against staged geometry the user has since touched up, where the
    /// first run matched the raw detections. That is deliberate and it is the MORE correct pass: touch-up
    /// only makes the new-image hold set truer (holds the detector missed, false ones deleted, positions
    /// corrected), and the warp field is estimated from those correspondences, so a later pass fits a
    /// better one. The resume is not "re-deriving stale state" — if anything the uninterrupted run is the
    /// one working from a coarser fit. What must NOT depend on which pass ran is the carryover payload,
    /// which is why <c>CollectCarryover</c> records a warp position for every predictable old hold rather
    /// than only for the ones this pass left unmatched (see the note there).
    /// </para>
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="use3DEvidence">
    /// Also match the new photos to the wall's 3D model for the new-hold triage (seconds per photo). Only the quick
    /// review asks for it; every other resume reads the decisions already stored.
    /// </param>
    Task<BigUpdateSession> ResumeAsync(Guid wallId, bool use3DEvidence = false);

    /// <summary>
    /// Promotes the staged update to live in one transaction: archives the outgoing photo, applies the
    /// carryover decisions in place on the old hold rows (preserving their identity and boulders),
    /// keeps/deletes the new-centre holds, brings every panel live, and persists the neighbour hold
    /// links (remapping any link that referenced a consumed centre hold onto the old hold that absorbed it).
    /// </summary>
    /// <param name="wallId">The wall to promote.</param>
    /// <param name="confirmation">What the user decided, plus the matcher's warp dictionaries.</param>
    /// <param name="expectedSessionId">
    /// The <see cref="Entities.WallUpdateSession"/> the caller believes it is finishing. REFUSES with a
    /// <see cref="WallUpdateSessionSupersededException"/> when that is not the wall's currently-open
    /// session, so a stale circuit cannot promote a LATER admin's staged photos under its own decisions.
    /// Null only for a legacy staged update that has no session row (and for service-level tests).
    /// </param>
    /// <param name="onlyFirstSetup">
    /// Nobody pressed Apply: refuse with <see cref="WallNoLongerEmptyException"/> unless the wall is still in its first setup,
    /// checked under the lock every photo and hold is saved under; and flag the wall for a look-over, as nobody saw its holds.
    /// </param>
    Task PromoteAsync(Guid wallId, BigUpdateConfirmation confirmation, Guid? expectedSessionId = null, bool onlyFirstSetup = false);

    /// <summary>
    /// Abandons the in-flight update: deletes every update-staged panel and its staged holds, leaving
    /// the live wall untouched. Takes the same <paramref name="expectedSessionId"/> guard as
    /// <see cref="PromoteAsync"/> — a stale Discard must not destroy the update that replaced it.
    /// </summary>
    Task DiscardAsync(Guid wallId, Guid? expectedSessionId = null);

    /// <summary>
    /// Which carried holds moved and what that does to their boulders, as the promote of <paramref name="confirmation"/>
    /// would act on it. The confirm screen lists it and its <see cref="HoldMoves.HoldMovePlan.Version"/> is part of the
    /// decisions fingerprint.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="confirmation">
    /// Exactly the payload that will be handed to <see cref="PromoteAsync"/> (the matcher's warp positions AND shapes included):
    /// the preview folds the accepted relocations in and applies the full-revision rule the way the promote does, so any other
    /// input gives a plan the promote refuses.
    /// </param>
    /// <returns>The plan.</returns>
    Task<HoldMoves.HoldMovePlan> PreviewHoldMovesAsync(Guid wallId, BigUpdateConfirmation confirmation);
}
