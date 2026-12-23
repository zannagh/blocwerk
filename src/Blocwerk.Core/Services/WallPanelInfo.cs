namespace Blocwerk.Core.Services;

/// <summary>
/// A big-wall panel's grid placement, without its photo bytes. The image is fetched separately
/// from the panel photo (live) or staged-photo endpoint. Covers both live panels and staged-only
/// panels that are still mid-confirmation.
/// </summary>
/// <param name="Id">The panel's id.</param>
/// <param name="Col">Grid column; 0 is the center panel.</param>
/// <param name="Row">Grid row; 0 is the center panel.</param>
/// <param name="IsLive">True when the panel has a promoted (live) photo.</param>
/// <param name="HasStaged">True when the panel carries an unpromoted staged photo.</param>
/// <param name="Generation">The generation this panel's photo/holds live at.</param>
/// <param name="IsOutdated">
/// True when the panel lags the wall's current generation (<see cref="Generation"/> is below
/// <c>Wall.CurrentGeneration</c>). Purely derived from existing per-panel generations — a wall
/// whose panels all sit at the same generation has none outdated. Surfaces the "needs update"
/// state once a subset of panels has been promoted ahead of the rest.
/// </param>
/// <param name="PhotoRevision">
/// The live photo's in-place revision (<see cref="Entities.WallPanel.PhotoRevision"/>): moves on a crop or its undo, so a
/// photo URL carrying it is a new URL for the browser's image cache.
/// </param>
/// <param name="PhotoSha">
/// The live photo's content hash (lowercase hex), read from the database with the rest of this record; null until the
/// row is hashed, or when the panel has no live photo. With it, <c>AssetUrls.Panel</c> hands out the
/// content-addressed URL; without it, the legacy panel route.
/// </param>
public record WallPanelInfo(
    Guid Id, int Col, int Row, bool IsLive, bool HasStaged, int Generation, bool IsOutdated, int PhotoRevision = 0, string? PhotoSha = null)
{
    public bool DetectionPending { get; init; }

    /// <summary>Gets a value indicating whether an admin had this earlier photo removed: a plain grey picture stands in its place.</summary>
    public bool PhotoRemoved { get; init; }

    /// <summary>
    /// <paramref name="photoUrl"/> with <c>rev=N</c> appended, so the live photo URL changes after a crop or its undo;
    /// unchanged for a photo never rewritten in place, so its URL (and every cached rendition of it) stays as it was.
    /// </summary>
    /// <param name="photoUrl">The panel's live photo URL, with or without a query.</param>
    /// <returns>The URL to render.</returns>
    public string WithPhotoRevision(string photoUrl) =>
        PhotoRevision > 0 ? photoUrl + (photoUrl.Contains('?') ? '&' : '?') + "rev=" + PhotoRevision : photoUrl;
}
