using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture;

/// <summary>
/// The in-app glyph capture: an admin uploads photos of a marker wall, the server does the rest
/// (markers, 3D solve on the compute worker, activation, textures). Every write is gated like the
/// other wall-admin actions — owner or admin of the wall, never from a kiosk tablet — and capture
/// operations derive the wall from the capture row, never from a client-supplied wall id.
/// </summary>
public interface IWallCaptureService
{
    /// <summary>False when no geometry compute service is configured; the UI then offers only the JSON import.</summary>
    bool IsComputeConfigured { get; }

    /// <summary>
    /// True when a splat (photo-real) worker is configured and frames can be taken from a video: only
    /// then does the UI offer the optional walk-along video.
    /// </summary>
    bool IsSplatConfigured { get; }

    /// <summary>
    /// True when walls WITHOUT markers can be captured here (<see cref="MarkerlessCaptureSupport"/>: <c>solve-sfm</c> and a
    /// splat worker that returns sparse.zip and takes anchors). Asks both workers; false when either is missing.
    /// </summary>
    Task<bool> IsMarkerlessAvailableAsync();

    /// <summary>
    /// Streams the draft's optional walk-along video to disk (replacing an earlier one) and checks it
    /// is a readable video. Its frames later feed ONLY the photo-real stage: no markers, no solve, no
    /// panel photos, not counted against <see cref="WallCapturePipelineOptions.MaxPhotos"/>. Admin only,
    /// never from a kiosk, only for a glyph wall with a splat worker. Refusals throw
    /// <see cref="InvalidOperationException"/> with a message for the admin.
    /// </summary>
    Task<CaptureVideoInfo> AddVideoAsync(Guid captureId, string? fileName, Stream content, CancellationToken ct);

    /// <summary>Removes the draft's video (no-op without one).</summary>
    Task RemoveVideoAsync(Guid captureId);

    /// <summary>The current user's open draft for the wall (with its photos), or null. Admin only.</summary>
    Task<WallCaptureDraft?> GetDraftAsync(Guid wallId);

    /// <summary>Opens a draft (or returns the user's existing one). Refused unless the wall declares markers.</summary>
    Task<WallCaptureDraft> CreateDraftAsync(Guid wallId);

    /// <summary>
    /// Stores one photo (metadata stripped), reads its EXIF camera facts and detects its markers.
    /// Refusals (HEIC, not an image, too big, too many, duplicate) throw <see cref="InvalidOperationException"/>
    /// with a message for the admin.
    /// </summary>
    Task<CapturePhotoResult> AddPhotoAsync(Guid captureId, string? fileName, byte[] bytes, CancellationToken ct);

    Task RemovePhotoAsync(Guid captureId, Guid photoId);

    /// <summary>Deletes a draft and its files.</summary>
    Task DiscardDraftAsync(Guid captureId);

    /// <summary>
    /// "Make sizes exact" on a draft: two points on one of its photos (stored-photo pixels) and the millimetres between them,
    /// for the feature solve's scale (<see cref="WallCapture.ScaleReferenceJson"/>); null removes it. Refused with a reason
    /// (<see cref="Services.UserFacingException"/>) when the photo is not in the draft or the points are unusable.
    /// </summary>
    Task SetScaleReferenceAsync(Guid captureId, CaptureScaleReference? reference);

    /// <summary>
    /// Uses an uploaded marker plan JSON for this draft (null/empty removes it again). Refused with the
    /// parse/validation errors when it is not a usable plan. When it differs from the wall's current plan
    /// it is saved as the wall's next plan revision; the draft records the revision either way.
    /// </summary>
    Task<CapturePlanResult> AttachPlanAsync(Guid captureId, string? planJson);

    /// <summary>
    /// Runs the draft with a stored revision of the wall's plan (e.g. the photos were taken before the
    /// markers of the current revision were mounted). Refused with a reason when the revision does not exist.
    /// </summary>
    Task<CapturePlanResult> UsePlanRevisionAsync(Guid captureId, int revision);

    /// <summary>
    /// Declarations for the segments seen in the draft's photos: from the marker plan when the draft has
    /// one; else pre-filled from the wall's previous capture, else from segments bound to a marker index,
    /// else defaults.
    /// </summary>
    Task<CaptureDeclarations> SuggestDeclarationsAsync(Guid captureId);

    /// <summary>
    /// Submits the draft to the pipeline. Returns the problems that prevent it (empty = started).
    /// <paramref name="splatQuality"/> is the photo-real view's quality profile (used only when a splat worker is configured).
    /// <paramref name="geometry"/> forces the marker or the feature path instead of the automatic choice.
    /// </summary>
    Task<IReadOnlyList<string>> StartAsync(
        Guid captureId,
        CaptureDeclarations declarations,
        string? notes,
        SplatQuality splatQuality = SplatQuality.High,
        CaptureGeometryOverride geometry = CaptureGeometryOverride.Auto);

    /// <summary>
    /// Retrains a finished capture's photo-real view at <paramref name="quality"/> from its stored photos
    /// and video frames. The current view stays until the new one succeeds. Admin only, never from a
    /// kiosk. Returns the problems that prevent it (empty = queued): no splat worker, not finished, no
    /// model, photos already expired, another capture of the wall running.
    /// </summary>
    Task<IReadOnlyList<string>> RetrainPhotoRealAsync(Guid captureId, SplatQuality quality);

    /// <summary>
    /// Finishes a capture's trained photo-real view again from the 3D runner's result kept on the server (crop, clean-up,
    /// export, install) and runs the whole post-capture chain on it; nothing is trained. Admin only, never from a kiosk.
    /// Returns the problems that prevent it (empty = queued): no splat worker, not finished, no kept result, another
    /// capture of the wall running.
    /// </summary>
    Task<IReadOnlyList<string>> RefinishPhotoRealAsync(Guid captureId);

    /// <summary>
    /// Renders the wall textures of a capture whose model is active again (only the textures job, in the background; the
    /// holds are then placed on them again). The capture's status and photo-real view are left alone, so it may run while
    /// the view trains. On success the texture half of the capture's error goes; on failure it records the new reason.
    /// Admin only, never from a kiosk. Returns the problems that prevent it (empty = queued). The photos are the capture's own
    /// stored ones (kept while its model is the wall's active one), so nothing new has to be shot; <paramref name="quality"/>
    /// picks how fine the textures are (<see cref="TextureQualityPresets"/>).
    /// </summary>
    Task<IReadOnlyList<string>> RerenderTexturesAsync(
        Guid captureId, TextureQuality quality = TextureQuality.Standard, TextureRoute route = TextureRoute.Host);

    /// <summary>
    /// Where each texture quality would run (<see cref="TextureRoutes"/>): the host's estimates, and for a quality that does not
    /// fit the host's memory budget in full the online 3D runner that could render it (with the textures queue's state), or why
    /// there is none. Admin only. <see cref="TextureRouting.None"/> when the capture has no readable model.
    /// </summary>
    Task<TextureRouting> GetTextureRoutingAsync(Guid captureId);

    /// <summary>
    /// What re-rendering the capture's textures would take at every quality (pixels, blend memory, whether the multi-view blend
    /// still fits the worker, relative duration). Admin only. Empty when the capture has no readable model.
    /// </summary>
    Task<IReadOnlyList<TextureQualityEstimate>> EstimateTextureQualitiesAsync(Guid captureId);

    /// <summary>
    /// Solves the 3D model of a finished capture whose model is active again from its kept photos (same solve request, in
    /// the background), registers it to the active model and activates it only when that holds (else it is stored and the
    /// reason noted). The photo-real view is kept (no GPU job); textures and follow-ups are redone for the new model.
    /// Admin only, never from a kiosk. Returns the problems that prevent it (empty = queued).
    /// </summary>
    Task<IReadOnlyList<string>> ResolveModelAsync(Guid captureId);

    /// <summary>
    /// The photos of any capture (draft or finished), for reuse as panel photos. Admin only, never a
    /// kiosk; the wall comes from the capture row. Reading never changes the capture.
    /// </summary>
    Task<IReadOnlyList<CapturePhotoResult>> GetPhotosAsync(Guid captureId);

    /// <summary>
    /// One photo's stored (metadata-stripped) bytes, gated like <see cref="GetPhotosAsync"/>. Throws
    /// <see cref="InvalidOperationException"/> when the photo is not part of the capture or its file is gone.
    /// </summary>
    Task<CapturePhotoFile> ReadPhotoAsync(Guid captureId, Guid photoId, CancellationToken ct);

    /// <summary>The wall's captures, newest first, drafts excluded. Admin only.</summary>
    Task<IReadOnlyList<WallCaptureSummary>> GetCapturesAsync(Guid wallId);

    /// <summary>Whether a scan's proposed 3D model waits for a person to confirm it. Admin only; a cheap check for the wall page.</summary>
    Task<bool> HasModelProposalAsync(Guid wallId);

    /// <summary>One capture, for polling. Admin only.</summary>
    Task<WallCaptureSummary?> GetCaptureAsync(Guid captureId);

    /// <summary>
    /// The textures of the wall's ACTIVE geometry model, for the 3D view. Visible to whoever may view
    /// the wall: a member, a share-link holder (pass the token; it is carried into the URLs) or the
    /// wall's own kiosk tablet. Empty when there is no model or it has no textures.
    /// </summary>
    Task<IReadOnlyList<WallGeometryTextureInfo>> GetActiveTexturesAsync(Guid wallId, string? shareToken = null);
}
