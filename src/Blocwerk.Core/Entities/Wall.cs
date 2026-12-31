using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

public class Wall
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(256)]
    public required string Name { get; set; }

    [MaxLength(1024)]
    public string? Description { get; set; }

    public byte[]? Photo { get; set; }

    [MaxLength(64)]
    public string? PhotoContentType { get; set; }

    /// <summary>SHA-256 of <see cref="Photo"/>, kept by <c>ContentHashStamp</c> on every save; null without bytes or before the backfill.</summary>
    public byte[]? PhotoSha256 { get; set; }

    public byte[]? StagedPhoto { get; set; }

    [MaxLength(64)]
    public string? StagedPhotoContentType { get; set; }

    /// <summary>SHA-256 of <see cref="StagedPhoto"/>, kept by <c>ContentHashStamp</c> on every save; null without bytes or before the backfill.</summary>
    public byte[]? StagedPhotoSha256 { get; set; }

    public DateTimeOffset? StagedAt { get; set; }

    public Guid? StagedByUserId { get; set; }

    public WallStagingMode StagingMode { get; set; }

    public Guid OwnerId { get; set; }

    [ForeignKey(nameof(OwnerId))]
    public User Owner { get; set; } = null!;

    /// <summary>
    /// The public share token: <c>/walls/{id}/shared/{token}</c> lets anyone look at the wall without joining it. Kept
    /// when a member leaves or is removed, so a link already handed around keeps working.
    /// </summary>
    [MaxLength(64)]
    public string? ShareToken { get; set; }

    /// <summary>
    /// The invite token: <c>/join/{token}</c> makes the signed-in holder a member. Separate from
    /// <see cref="ShareToken"/>, so it can be replaced (an admin's rotate, a removal, a member leaving) without ending
    /// the public share link. Walls from before the split started with both the same.
    /// </summary>
    [MaxLength(64)]
    public string? JoinToken { get; set; }

    public int Angle { get; set; }

    public List<ShapePoint>? BorderPoints { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? LastResetAt { get; set; }

    public int CurrentGeneration { get; set; }

    /// <summary>
    /// When true the wall is in "update mode": everyone except the admin who enabled it (see
    /// <see cref="MaintenanceByUserId"/>) sees a "this wall is currently being updated" notice
    /// instead of the wall, so an in-progress re-shoot/update is hidden from members until done.
    /// </summary>
    public bool UnderMaintenance { get; set; }

    /// <summary>The user who put the wall into update mode; they still see the real wall.</summary>
    public Guid? MaintenanceByUserId { get; set; }

    /// <summary>
    /// When true, a registered kiosk tablet bolted to THIS wall may create a boulder with nobody
    /// signed in. <b>Default false, and deliberately opt-in per wall</b> — it is the only write in
    /// the app an unauthenticated caller can reach, so it must be a decision a wall admin made on
    /// purpose for one gym, not a capability every kiosk wall silently acquires.
    /// </summary>
    /// <remarks>
    /// This flag alone authorises nothing. It is the last of four conditions, all of which must
    /// hold: a valid kiosk device cookie, whose key still validates against the database, whose wall
    /// is exactly this wall, and this flag. See <c>KioskAnonymousSetting</c>.
    /// </remarks>
    public bool AllowAnonymousKioskSetting { get; set; }

    /// <summary>
    /// When true, the kiosk tablet bolted to THIS wall may act on keyboard shortcuts.
    /// <b>Default false, and deliberately opt-in per wall</b> — a kiosk is a shared, unattended
    /// tablet, so any passer-by (or a stray bluetooth keyboard left on the bench) could otherwise
    /// drive destructive editor shortcuts without ever touching the screen.
    /// </summary>
    /// <remarks>
    /// Only a wall admin, from their own device, can turn this on: a kiosk session must never be
    /// able to grant itself the capability. See <c>IWallService.SetKioskKeyboardShortcutsAsync</c>.
    /// </remarks>
    public bool AllowKioskKeyboardShortcuts { get; set; }

    /// <summary>
    /// When true, the kiosk tablet bound to THIS wall gets the scan view (the zoomed-in scan tiles and the 3D
    /// magnifier) like a member does. <b>Default false, and opt-in per wall</b>: the imagery is made from the capture
    /// video and can show people. Only a wall admin, from their own device, can change it. It is about the tablet only:
    /// share links and read-only guests get no scan view, and a public wall's visitors get one either way.
    /// See <c>ScanViewAccess</c> and <c>ScanViewService.GetPublicAsync</c>.
    /// </summary>
    public bool ShowScanViewOnKiosk { get; set; }

    /// <summary>
    /// When true, boulders of THIS wall can have a grade between two neighbours ("6B+/6C"). <b>Default false.</b> A
    /// moderator can change it (<c>IWallService.SetInBetweenGradesAsync</c>). Switched off again, boulders keep the grades they
    /// have, and nobody can pick a new one.
    /// </summary>
    public bool AllowInBetweenGrades { get; set; }

    /// <summary>
    /// The walls whose boulders can have a grade between two neighbours: those that switched them on
    /// (<see cref="AllowInBetweenGrades"/>), and every section of a gym, which has no switch.
    /// </summary>
    public static readonly Expression<Func<Wall, bool>> TakesInBetweenGrades = w => w.AllowInBetweenGrades || w.Kind == WallKind.Section;

    /// <summary>
    /// When true, the deployment's own 3D runner (<see cref="RunnerScope.Deployment"/>) never works for THIS wall: no
    /// scan, no photo-real view, no other 3D job, no recognition of its photos. <b>Default false</b>: the deployment runner serves every wall, after
    /// the wall's own and approved shared runners. Only a wall admin can change it.
    /// </summary>
    public bool DeploymentRunnerOptOut { get; set; }

    /// <summary>
    /// "Only my own runners": no photo of the wall is searched, outlined, measured or turned into 3D by this server or by
    /// anybody else's runner; with none of its own online the work waits. A gym's switch of the same name covers its walls.
    /// </summary>
    public bool OnlyOwnRunners { get; set; }

    /// <summary>
    /// When the wall's admins were told that the deployment's own runner works on its photos, or null while it never took
    /// such a job. Set once, by the recognition queue.
    /// </summary>
    public DateTimeOffset? DeploymentRunnerNoticeAt { get; set; }

    /// <summary>
    /// True for the instance's demo wall: an anonymised wall anyone may read through its share token, which
    /// <c>GET /api/v1/demo</c> hands out. <b>Default false.</b> Nobody can join it, invite to it, make visitor links
    /// for it, pair a kiosk with it, make a wall API key for it or give it a 3D runner (<c>DemoWallGuard</c>), so nothing but the app admin's
    /// refresh writes to it. Set only by the server, never through a wall setting.
    /// </summary>
    public bool IsDemo { get; set; }

    /// <summary>
    /// Whether anybody may read this wall without an account. <b>Default false.</b> Read only by <c>PublicWalls</c> and by
    /// the wall query filter of a context stamped <see cref="Data.BlocwerkDbContext.PublicOnly"/>; only the owner sets it, through <c>PublicWallService</c>.
    /// </summary>
    public bool IsPublic { get; set; }

    /// <summary>
    /// Whether visitors of this public wall see its leaderboard. <b>Default false.</b> Read and written only by
    /// <c>PublicWalls</c>: the owner's setting, cleared when the wall becomes private, and without effect on a gym's wall.
    /// </summary>
    public bool VisitorsSeeLeaderboard { get; set; }

    /// <summary>
    /// On a demo wall (<see cref="IsDemo"/>): the wall it is copied from, which a refresh copies again in place. Null on
    /// every other wall. Not a foreign key: deleting the source leaves it as it is, and a refresh then fails with "The
    /// source wall does not exist." while the demo keeps what it last copied. Set only by the demo copy.
    /// </summary>
    public Guid? DemoSourceWallId { get; set; }

    /// <summary>
    /// Whether this is a wall or a section of a gym, which only shares the table with them. <b>Default a wall.</b> A
    /// section always has a gym, its owner is the gym's owner, and <see cref="IsActive"/> says whether it is archived.
    /// Set once, by <c>GymSectionService</c>.
    /// </summary>
    public WallKind Kind { get; set; }

    /// <summary>
    /// The gym this wall is a spray wall of, or a section of (<see cref="Kind"/>); null on a home wall. The gym's admins and moderators hold the same role on
    /// the wall (<c>GymWallAccess</c>), and the wall is public whatever <see cref="IsPublic"/> says (<c>PublicWalls</c>).
    /// </summary>
    public Guid? GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym? Gym { get; set; }

    /// <summary>
    /// On a wall copied into a demo: how many days (1-7) every copied time moves back. Drawn once, at the wall's first
    /// copy, and kept for every later copy and refresh, so comparing copies never reveals the real days. Null on a wall
    /// never copied. Set only by the demo copy.
    /// </summary>
    public int? DemoDayShift { get; set; }

    /// <summary>
    /// The <see cref="CurrentGeneration"/> at which an editor declared cross-panel hold linking done,
    /// which hides the "link holds across panels" callout on the wall page. Null means never declared.
    /// </summary>
    /// <remarks>
    /// <b>Storing the generation rather than a bool is the whole point: it SELF-INVALIDATES.</b> A
    /// promote bumps <see cref="CurrentGeneration"/>, so the stored value falls behind and the wall
    /// reads as not finalized again without the promote path knowing this flag exists. Only equality
    /// counts as finalized — a value greater than the current generation (a rolled-back or stale
    /// write) must not silently keep the callout hidden. Events that invalidate the links WITHIN a
    /// generation (a panel confirmed live, a panel's holds re-detected) reset it to null explicitly.
    /// Linking or unlinking individual holds deliberately does NOT reset it: that happens inside the
    /// link tool, where the editor can see the state and switch the reminder back on by hand.
    /// </remarks>
    public int? LinksFinalizedGeneration { get; set; }

    /// <summary>
    /// Column of the panel cell whose values win when linked holds disagree (the "Panel that wins for linked holds"
    /// setting, written by
    /// <c>LinkedHoldWinnerService</c>). A cell rather than a panel id, because a wall update replaces the panel rows but not the grid.
    /// Null (with <see cref="LinkedHoldWinnerRow"/>) means the wall's centre panel.
    /// </summary>
    public int? LinkedHoldWinnerCol { get; set; }

    /// <summary>Row of the winner cell; see <see cref="LinkedHoldWinnerCol"/>.</summary>
    public int? LinkedHoldWinnerRow { get; set; }

    /// <summary>The configured winner cell, or null when the wall uses its centre panel.</summary>
    /// <returns>The cell.</returns>
    public (int Col, int Row)? WinnerCell() =>
        LinkedHoldWinnerCol is { } c && LinkedHoldWinnerRow is { } r ? (c, r) : null;

    /// <summary>
    /// The <c>LinkedHoldSync.Version</c> of the last startup reconciliation of this wall's linked holds. The
    /// startup pass runs for a wall only while this is below the current version, so it runs once. Written
    /// outside the journal on purpose: undoing the sync batch must not make the next start redo it.
    /// </summary>
    public int? LinkedHoldSyncVersion { get; set; }

    /// <summary>
    /// Opt-in switch for the experimental glyph (ArUco marker) wall geometry. <b>Default false.</b>
    /// While false, every glyph-derived value (marker observations, geometry models, metric hold
    /// fields) is ignored and the normalized per-panel pipeline behaves exactly as before.
    /// </summary>
    public bool GlyphsEnabled { get; set; }

    /// <summary>
    /// The printed marker size for this wall — the side of the black square, in millimetres. Null
    /// when unknown. Sheets of several sizes share ids, so the scale can never be inferred from an id.
    /// </summary>
    public double? MarkerSizeMm { get; set; }

    /// <summary>
    /// "Volumes on this wall have flat sides" (default off): newly detected volumes get flat faces automatically when
    /// they fit well (<see cref="WallVolume.HasFlatSides"/>); each volume can still be switched back.
    /// </summary>
    public bool VolumesHaveFlatSides { get; set; }

    /// <summary>
    /// "Someone should look over this wall": set when an applied panel update left findings nobody answered
    /// (<see cref="WallLookOverFinding"/>), and cleared only when a wall admin or moderator finishes the look-over.
    /// Null means no look-over is waiting.
    /// </summary>
    public DateTimeOffset? LookOverPendingSince { get; set; }

    /// <summary>The generation of the update that last set <see cref="LookOverPendingSince"/>.</summary>
    public int? LookOverGeneration { get; set; }

    /// <summary>
    /// The generation whose kept-unconfirmed holds (<see cref="Hold.KeptUnconfirmedGeneration"/>) are established:
    /// set by the update that produces the generation, or by the one-time startup step for a generation applied
    /// before the state existed. Guards that step, so a hold a person confirmed is never marked again.
    /// </summary>
    public int? KeptHoldsGeneration { get; set; }

    /// <summary>When the last look-over was finished.</summary>
    public DateTimeOffset? LookOverCompletedAt { get; set; }

    /// <summary>Who finished it.</summary>
    public Guid? LookOverCompletedByUserId { get; set; }

    public ICollection<WallMember> Members { get; set; } = [];

    public ICollection<Hold> Holds { get; set; } = [];

    public ICollection<Boulder> Boulders { get; set; } = [];

    public ICollection<WallReset> Resets { get; set; } = [];

    /// <summary>
    /// Sub-areas of the wall with their own inclination. Empty means the wall is a single
    /// plane and <see cref="Angle"/> plus <see cref="BorderPoints"/> describe it.
    /// </summary>
    public ICollection<WallSegment> Segments { get; set; } = [];

    /// <summary>
    /// The images making up the wall. Empty on a
    /// wall without a photo yet.
    /// </summary>
    public ICollection<WallPanel> Panels { get; set; } = [];
}
