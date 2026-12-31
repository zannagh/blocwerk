using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

public interface IWallService
{
    Task<Wall> CreateWallAsync(string name, string? description, int angle = 0);

    /// <summary>As <see cref="CreateWallAsync"/>, for a wall in a gym the caller helps run; it is public from the start.</summary>
    Task<Wall> CreateGymWallAsync(string name, string? description, int angle, Gyms.GymWallPlacement gym, CancellationToken ct = default);

    /// <summary>Saves a form once with its optional photo and starts requested detection in the background.</summary>
    Task<Wall> CreateFromFormAsync(Guid key, string name, string? description, int angle, byte[]? photo,
        string? contentType, bool autoDetect, CancellationToken ct, Gyms.GymWallPlacement? gym = null, bool onlyOwnRunners = false);

    Task RetryInitialDetectionAsync(Guid wallId);

    Task<Wall?> GetWallAsync(Guid wallId);

    Task<Wall?> GetWallByShareTokenAsync(string shareToken);

    /// <summary>
    /// The display names of every boulder's setters on the wall, keyed by boulder id, in one query.
    /// Boulders without a recorded setter are absent; callers fall back to the creator. Empty for a caller who
    /// cannot see the wall; pass the share token on the share route. Drafts' setters are left out unless the
    /// caller is a member. Throws for an anonymous caller that is neither a share viewer nor the wall's kiosk.
    /// </summary>
    Task<Dictionary<Guid, List<string>>> GetBoulderSetterNamesAsync(Guid wallId, string? shareToken = null);

    /// <summary>
    /// The climbable segments of the wall that a scan measured, in the wall's order, each with its set and its measured
    /// angle. Empty when no scan measured the wall, for a caller who cannot see the wall, and while update mode hides it
    /// from the caller; pass the share token on the share route. Throws for an anonymous caller that is neither a share
    /// viewer nor the wall's kiosk.
    /// </summary>
    Task<IReadOnlyList<WallMeasuredAngle>> GetMeasuredAnglesAsync(Guid wallId, string? shareToken = null);

    Task<List<Wall>> GetMyWallsAsync();

    Task<Wall> UpdateWallAsync(Guid wallId, string name, string? description, int? angle = null);

    Task DeleteWallAsync(Guid wallId);

    Task<Wall> UploadPhotoAsync(Guid wallId, byte[] photo, string contentType, bool autoDetect = true);

    /// <summary>
    /// <see cref="UploadPhotoAsync"/> for a wall that has no photo and no panels yet, checked and uploaded under a per-wall
    /// lock, so two concurrent uploads never both store one. With <c>autoDetect</c> the photo is saved first and its holds are
    /// searched for in the background. Throws <see cref="UserFacingException"/> with
    /// <c>WallService.FirstPhotoTakenMessage</c> when the wall already has a photo or panels.
    /// </summary>
    Task<Wall> UploadFirstPhotoAsync(Guid wallId, byte[] photo, string contentType, bool autoDetect = true);

    /// <summary>
    /// Applies a settings-card change in one save: only the fields that are set are written. Owner or Admin member only;
    /// the kiosk permissions never from a kiosk session.
    /// </summary>
    Task<Wall> UpdateSettingsAsync(Guid wallId, WallSettingsUpdate update);

    Task<Hold> MarkHoldModifiedAsync(Guid holdId);

    /// <summary>
    /// Settles the hold and brings back the historic boulders on <paramref name="holdId"/> that are whole: no hold was ever
    /// taken out of them by a delete (<see cref="Boulder.LostHold"/>), and every hold they have is on the wall as it is now
    /// and not under review. The others stay historic. Returns the number of boulders restored.
    /// </summary>
    Task<int> RestoreBouldersForUnchangedHoldAsync(Guid holdId, CancellationToken ct = default);

    /// <summary>
    /// Makes a virtual (placeholder) hold actual by merging it into an existing detected hold.
    /// The virtual hold survives (keeping its Id so its boulders stay linked) and adopts the
    /// detected hold's geometry and appearance; the detected hold's boulders and its links to neighbouring
    /// photos move onto the survivor, its name, grip type, pull, squeeze and product fill what the survivor
    /// has not, and it is then deleted. Refused when both are linked to different holds of one photo. Not
    /// gated to staging.
    /// </summary>
    Task MergeVirtualHoldAsync(Guid virtualHoldId, Guid actualHoldId, CancellationToken ct = default);

    /// <summary>
    /// Merges two VIRTUAL holds that stand for the same physical hold. The survivor keeps its own
    /// geometry, colour, category and virtual flag — this is a dedupe, not a promotion. Every
    /// BoulderHold on the duplicate is re-pointed onto the survivor (Type/Usage reconciled when a
    /// boulder used both), so no boulder is lost and none is marked historic; the duplicate hold
    /// row and any HoldLink touching it are then deleted.
    /// </summary>
    Task MergeDuplicateVirtualHoldsAsync(Guid survivorHoldId, Guid duplicateHoldId, CancellationToken ct = default);

    /// <summary>
    /// Promotes a virtual (placeholder) hold to an actual hold in place, clearing its virtual
    /// flag while leaving its Id, geometry and boulder links untouched. Not gated to staging.
    /// </summary>
    Task PromoteVirtualHoldAsync(Guid virtualHoldId, CancellationToken ct = default);

    /// <summary>
    /// Replaces the wall's invite (join) token, so the old invite link stops joining. Admins only, never from a kiosk.
    /// The public share token is left alone.
    /// </summary>
    Task<string> RotateJoinTokenAsync(Guid wallId);

    /// <summary>
    /// Returns the wall's invite (join) token so any member can invite others, minting one only when the
    /// wall has none yet. Non-destructive: an existing token is returned unchanged (unlike
    /// <see cref="RotateJoinTokenAsync"/>, which replaces it). Refused for kiosk sessions.
    /// </summary>
    Task<string> GetOrCreateJoinTokenAsync(Guid wallId);

    /// <summary>The wall an invite token belongs to (slim row, no photos), or null; for the signed-out Join page.</summary>
    Task<Wall?> GetWallByJoinTokenAsync(string joinToken);

    /// <summary>Joins the wall whose invite (join) token this is, as a member. Not the public share token.</summary>
    Task<Wall> JoinWallAsync(string joinToken);

    Task<byte[]?> GetPhotoAsync(Guid wallId);

    Task<byte[]?> GetPhotoByShareTokenAsync(Guid wallId, string shareToken);

    /// <summary>
    /// The live photo's <see cref="WallPhotoTag"/> under the same gate as
    /// <see cref="GetPhotoAsync"/> (or <see cref="GetPhotoByShareTokenAsync"/> when
    /// <paramref name="shareToken"/> is given), read without touching the blob.
    /// </summary>
    Task<WallPhotoTag?> GetPhotoTagAsync(Guid wallId, string? shareToken);

    /// <summary>
    /// The holds captured at a specific, possibly retired, generation. Used to render
    /// a historic boulder against the wall as it looked when it was set.
    /// </summary>
    Task<List<Hold>> GetHoldsForGenerationAsync(Guid wallId, int generation);

    /// <summary>
    /// The wall's live holds as <see cref="GetWallAsync"/> reads them, but only where they are: id, position, radius,
    /// colour and generation, without outlines. For a page that frames the photo or counts colours, not one that draws them.
    /// </summary>
    Task<List<Hold>> GetLiveHoldPlacesAsync(Guid wallId);

    /// <summary>
    /// The wall photo as it looked at the given generation. Falls back to the live
    /// photo for the current generation; null when that generation was never archived.
    /// </summary>
    Task<WallPhoto?> GetPhotoForGenerationAsync(Guid wallId, int generation);

    Task<WallPhoto?> GetPhotoForGenerationByShareTokenAsync(Guid wallId, string shareToken, int generation);

    /// <summary>
    /// The <see cref="WallPhotoTag"/> of the photo <see cref="GetPhotoForGenerationAsync"/> would
    /// return, read without touching the blob. A retired generation comes back with
    /// <see cref="WallPhotoTag.IsArchived"/> set, because those bytes can never change again.
    /// </summary>
    Task<WallPhotoTag?> GetPhotoTagForGenerationAsync(Guid wallId, string? shareToken, int generation);

    /// <summary>
    /// Adds a hold to the wall. <paramref name="wallPanelId"/> is the panel the user was looking at
    /// when placing it (big walls); the hold is then stamped with that panel and the PANEL's own
    /// generation, so it renders on the right photo. Omit it — or place while an update is staged —
    /// and the hold keeps its historical shape: no panel, wall-level generation. <paramref name="pull"/> is the pull
    /// direction the editor set on the new hold before saving it (<see cref="Hold.GetPull"/>), <paramref name="productId"/> its
    /// shared product, <paramref name="squeeze"/> its squeeze axis (a merged product's id is taken as the product it became).
    /// <paramref name="shapeControlPoints"/> are a smooth outline's control points, stored as <see cref="UpdateHoldAsync"/>
    /// stores them: the outline is then the curve through them, and without <paramref name="shapePoints"/> they are ignored.
    /// </summary>
    Task<Hold> AddHoldAsync(Guid wallId, double x, double y, double radius, string? color, HoldCategory category = HoldCategory.Hand, List<ShapePoint>? shapePoints = null, bool isVirtual = false, HoldMaterial? material = null, HoldHandType? handType = null, Guid? wallPanelId = null, ShapePoint? pull = null, Guid? productId = null, ShapePoint? squeeze = null, List<ShapePoint>? shapeControlPoints = null, string? name = null, bool isOnKickboard = false, HoldProducts.HoldSetPlace place = default);

    /// <summary>
    /// Writes one hold. <paramref name="edit"/> carries the geometry (always written) plus a
    /// tri-state per appearance field, so a partial payload touches nothing it did not name — the
    /// nullable parameter list this replaced silently cleared colour, material and hand-type.
    /// </summary>
    Task<Hold> UpdateHoldAsync(Guid holdId, HoldEdit edit);

    Task DeleteHoldAsync(Guid holdId);

    /// <summary>
    /// <see cref="DeleteHoldAsync"/>, answering with the boulders the delete retired (made historic), so a caller can
    /// name them to the user.
    /// </summary>
    Task<IReadOnlyList<RetiredBoulder>> DeleteHoldRetiringAsync(Guid holdId);

    Task SetBorderPointsAsync(Guid wallId, List<ShapePoint> points);

    Task<List<WallMember>> GetMembersAsync(Guid wallId);

    /// <summary>
    /// The members admin's list: <see cref="GetMembersAsync"/>, except that a wall admin also gets the hidden accounts,
    /// marked (<see cref="WallMember.IsHidden"/>), so they can remove them. Only for that list: never a picker, a
    /// leaderboard or a count.
    /// </summary>
    Task<List<WallMember>> GetMemberListAsync(Guid wallId);

    /// <summary>
    /// Whether the signed-in caller may write social data (ticks, comments, favorites) on the wall: the same
    /// membership filter the services gate those writes on. False for an anonymous caller and for a guest.
    /// </summary>
    Task<bool> IsMemberAsync(Guid wallId);

    /// <summary>
    /// True when both users are members of at least one common wall. Used to gate whether a viewer
    /// may see another member's profile. Independent of the current-user context.
    /// </summary>
    Task<bool> UsersShareAWallAsync(Guid userA, Guid userB);

    Task SetMemberRoleAsync(Guid wallId, Guid userId, WallRole role);

    /// <summary>
    /// Puts the wall into (or out of) "update mode". While enabled, every viewer except the admin who
    /// enabled it sees a "currently being updated" notice instead of the wall. Requires the caller to
    /// be the wall owner or an Admin member.
    /// </summary>
    Task SetMaintenanceAsync(Guid wallId, bool underMaintenance);

    /// <summary>
    /// Turns anonymous kiosk setting on or off for this wall (<c>Wall.AllowAnonymousKioskSetting</c>).
    /// Requires the caller to be the wall owner or an Admin member.
    /// </summary>
    /// <remarks>
    /// Off by default and off for every existing wall: this is the opt-in behind the app's only
    /// unauthenticated write, so it must be a decision somebody made rather than one they inherited.
    /// A kiosk session cannot call it — the wall is administered from an admin's own device — which
    /// keeps a tablet from granting itself the capability.
    /// </remarks>
    Task SetAnonymousKioskSettingAsync(Guid wallId, bool allowed);

    /// <summary>
    /// Turns keyboard shortcuts on or off for this wall's kiosk tablet
    /// (<c>Wall.AllowKioskKeyboardShortcuts</c>). Requires the caller to be the wall owner or an
    /// Admin member.
    /// </summary>
    /// <remarks>
    /// Off by default and off for every existing wall: a kiosk is a shared, unattended tablet, and a
    /// keyboard within reach of anyone walking past should not be able to drive destructive editor
    /// shortcuts. A kiosk session cannot call it — the wall is administered from an admin's own
    /// device — which keeps a tablet from granting itself the capability.
    /// </remarks>
    Task SetKioskKeyboardShortcutsAsync(Guid wallId, bool allowed);

    /// <summary>
    /// Turns the scan view (scan zoom and 3D magnifier) on or off for this wall's kiosk tablet
    /// (<c>Wall.ShowScanViewOnKiosk</c>). Requires the caller to be the wall owner or an Admin member.
    /// </summary>
    /// <remarks>
    /// Off by default: the scan imagery is made from the capture video and can show people. A kiosk session cannot call
    /// it, so a tablet cannot grant itself the imagery.
    /// </remarks>
    Task SetKioskScanViewAsync(Guid wallId, bool shown);

    /// <summary>
    /// Allows or stops in-between grades ("6B+/6C") on the wall (<c>Wall.AllowInBetweenGrades</c>). Requires the caller to be
    /// a moderator or above. Boulders keep the grades they have.
    /// </summary>
    Task SetInBetweenGradesAsync(Guid wallId, bool allowed);
}
