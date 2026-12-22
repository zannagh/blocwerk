// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Erases where a scan's photo (HEIC or JPEG) was taken, and what can hold a person's name, in place: the file keeps its size,
/// its picture and the camera's EXIF (the pipeline needs the lens). <see cref="StoredPhotoSanitizer"/> cannot do this: it knows no HEIC, drops the lens and
/// changes the size, which a scan's manifest fixes. Erased are all of the EXIF but <see cref="ExifKeptTags"/>, all XMP, the colour
/// profile's texts (<see cref="IccTexts"/>), in a HEIC what <see cref="HeicTexts"/> lists, and in a JPEG every segment
/// the picture does not need and everything behind the picture (a motion photo's video, a gain map).
/// <para>
/// The result replaces the stored photo, so a wrong length in a damaged file must never reach the picture: everything is looked
/// up first (<see cref="PhotoPlaces"/>) and tried on a copy. What does not fit is <see cref="PhotoPlaceResult.Unreadable"/>,
/// never "nothing to erase", and then the bytes stay exactly as they were.
/// </para>
/// </summary>
public static class PhotoPlaceEraser
{
    /// <summary>Erases the place and the names from <paramref name="file"/>; a second run changes nothing.</summary>
    /// <param name="file">The photo's bytes, changed in place, and only when the result is <see cref="PhotoPlaceResult.Erased"/>.</param>
    /// <returns>What became of it.</returns>
    public static PhotoPlaceResult Erase(byte[] file)
    {
        var kind = CapturePhotoFormat.Sniff(file);
        if (kind is not (CapturePhotoKind.Jpeg or CapturePhotoKind.Heic))
        {
            return PhotoPlaceResult.Unreadable;
        }

        try
        {
            var clean = file.ToArray();
            foreach (var write in kind == CapturePhotoKind.Jpeg ? PhotoPlaces.InJpeg(file) : PhotoPlaces.InHeic(file))
            {
                clean.AsSpan(write.Range.Start, write.Range.Length).Fill(write.Fill);
            }

            if (NamesAPlace(clean))
            {
                return PhotoPlaceResult.Unreadable;
            }

            if (clean.AsSpan().SequenceEqual(file))
            {
                return PhotoPlaceResult.Clean;
            }

            clean.CopyTo(file, 0);
            return PhotoPlaceResult.Erased;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            return PhotoPlaceResult.Unreadable;
        }
    }

    /// <summary>
    /// Looks at the whole result once more, not only where metadata belongs: no XMP packet and no EXIF block with GPS entries
    /// is left anywhere. One that the file's structure does not name is not erased, it makes the photo unreadable.
    /// </summary>
    private static bool NamesAPlace(byte[] file) =>
        file.AsSpan().IndexOf("22-rdf-syntax-ns#"u8) >= 0 || file.AsSpan().IndexOf(":xmpmeta"u8) >= 0
        || file.AsSpan().IndexOf("</rdf:RDF>"u8) >= 0
        || ExifNamesAPlace(file, "II*\0"u8) || ExifNamesAPlace(file, "MM\0*"u8);

    private static bool ExifNamesAPlace(byte[] file, ReadOnlySpan<byte> header)
    {
        for (var at = Next(file, header, 0); at >= 0; at = Next(file, header, at + 1))
        {
            if (ExifPlaces.NamesAPlace(file.AsSpan(at), marked: file.AsSpan(0, at).EndsWith("Exif\0\0"u8)))
            {
                return true;
            }
        }

        return false;
    }

    private static int Next(byte[] file, ReadOnlySpan<byte> what, int from)
    {
        var at = file.AsSpan(from).IndexOf(what);
        return at < 0 ? -1 : from + at;
    }
}
