namespace Blocwerk.Core.Services;

/// <summary>
/// One photo of a big-wall update capture, placed on the sparse panel grid. Exactly one photo
/// must be the centre at (0,0); the rest are its orthogonal neighbours.
/// </summary>
/// <param name="Image">Encoded image bytes (JPEG/PNG).</param>
/// <param name="ContentType">The image MIME type, e.g. <c>image/jpeg</c>.</param>
/// <param name="Col">Grid column; 0 is the centre panel.</param>
/// <param name="Row">Grid row; 0 is the centre panel.</param>
/// <param name="Locate">
/// A scan's panel: the facet point under a spot of the picture (fractions of width and height). Null for a photo.
/// </param>
public record BigUpdatePhoto(
    byte[] Image, string ContentType, int Col, int Row, Func<double, double, Capture.ScanImport.ScanPlanePoint?>? Locate = null)
{
    private string? photoKey;

    /// <summary>Gets the key recognition jobs of this photo carry (hashed once, however many steps ask).</summary>
    public string PhotoKey => photoKey ??= Recognition.Remote.RecognitionPhotoScope.KeyOf(Image);
}
