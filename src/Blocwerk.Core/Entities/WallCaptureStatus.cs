namespace Blocwerk.Core.Entities;

/// <summary>Lifecycle of a <see cref="WallCapture"/>. Stored as its integer value; never renumber.</summary>
public enum WallCaptureStatus
{
    /// <summary>Photos are being uploaded; nothing runs yet. Abandoned drafts are swept after a day.</summary>
    Draft = 0,

    /// <summary>Submitted; waiting for the (single) capture worker.</summary>
    Queued = 1,

    /// <summary>Reading photos and detecting markers.</summary>
    Detecting = 2,

    /// <summary>The compute service is solving the 3D wall model.</summary>
    Solving = 3,

    /// <summary>The model is active; the compute service is rendering per-facet textures.</summary>
    Texturing = 4,

    /// <summary>Done: model active and textures stored.</summary>
    Succeeded = 5,

    /// <summary>The model is active, but the textures could not be produced (see Error).</summary>
    SucceededWithoutTextures = 6,

    /// <summary>Stopped with an error (see Error). Nothing was activated.</summary>
    Failed = 7,

    /// <summary>
    /// Model and textures are done and live; the splat worker is training the photo-real view. Only
    /// reached when a splat service is configured.
    /// </summary>
    Splatting = 8,

    /// <summary>
    /// Model (and textures) are active, but the photo-real view could not be made (see Error). The
    /// capture itself succeeded; a texture failure still reports as <see cref="SucceededWithoutTextures"/>.
    /// </summary>
    SucceededWithoutSplat = 9,

    /// <summary>
    /// Done without an error: the model was computed and stored, but NOT activated, because it could not be tied to the
    /// active model's frame (see Error for the reason). Nothing downstream ran; an admin may activate it by hand.
    /// </summary>
    StoredNotActivated = 10,

    /// <summary>
    /// An iPhone scan (<see cref="WallCaptureGeometryMode.Device"/>) whose package arrived complete and verified, waiting for
    /// processing. Nothing runs on it yet; no worker, sweep or retention rule picks it up.
    /// </summary>
    Received = 11,

    /// <summary>A received scan whose processing job waits for a 3D runner (or for a result an admin uploads by hand).</summary>
    ProcessingQueued = 12,

    /// <summary>A runner holds the scan's processing job; the stage says the pipeline step.</summary>
    Processing = 13,

    /// <summary>The processing result was accepted; the wall update is being prepared from it.</summary>
    Importing = 14,

    /// <summary>The scan's update review is open on the wall (applied or discarded there).</summary>
    Imported = 15,

    /// <summary>Processing or the import failed; the stage says why. The scan (and a checked result) is kept for a retry.</summary>
    ProcessingFailed = 16,

    /// <summary>
    /// A scan of a wall without a 3D model made one, stored as the wall's proposed model (inactive). A person confirms it
    /// (it becomes active and the scan's update is prepared) or discards it (the scan fails, its result kept for a retry).
    /// </summary>
    ModelProposed = 17,
}
