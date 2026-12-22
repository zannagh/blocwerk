// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Erases where a scan's photo (HEIC or JPEG) was taken, and what can hold a person's name, in place: the file keeps its size, its
/// picture and the camera's EXIF (the pipeline needs the lens). <see cref="StoredPhotoSanitizer"/> cannot do this: it knows no
/// HEIC, drops the lens and changes the size, which a scan's manifest fixes. Erased are the GPS block, the names, the free
/// text and the camera maker's private block of every EXIF block in the file, all XMP, and in a JPEG every segment the picture does not
/// need and everything behind the picture (a motion photo's video, a gain map).
/// What cannot be read to the end is <see cref="PhotoPlaceResult.Unreadable"/>, never "nothing to erase".
/// </summary>
public static class PhotoPlaceEraser
{
    /// <summary>Erases the place and the names from <paramref name="file"/>; a second run changes nothing.</summary>
    /// <param name="file">The photo's bytes, changed in place.</param>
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
            var erased = kind == CapturePhotoKind.Jpeg && EraseJpeg(file);
            var gps = ExifGpsEraser.Erase(file);
            erased |= EraseBetween(file, "<x:xmpmeta"u8, "</x:xmpmeta>"u8);
            erased |= EraseBetween(file, "<rdf:RDF"u8, "</rdf:RDF>"u8);
            return gps == PhotoPlaceResult.Unreadable || !IsClean(file) ? PhotoPlaceResult.Unreadable
                : erased ? PhotoPlaceResult.Erased
                : gps;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            return PhotoPlaceResult.Unreadable;
        }
    }

    /// <summary>
    /// Looks at the result once more, the way a reader does: the photo's own EXIF block, found through the file's index, has no
    /// GPS entries and nothing personal, and nothing of an XMP packet is left (one without its end, or with names of its own).
    /// </summary>
    private static bool IsClean(byte[] file)
    {
        var tiff = ExifCameraReader.FindTiff(file);
        var exif = tiff.IsEmpty ? file.AsSpan().IndexOf("Exif\0\0"u8) < 0 : ExifGpsEraser.IsClean(tiff);
        return exif && file.AsSpan().IndexOf("22-rdf-syntax-ns#"u8) < 0 && file.AsSpan().IndexOf("<x:xmpmeta"u8) < 0;
    }

    /// <summary>The packet becomes spaces, which is an empty one for every reader.</summary>
    private static bool EraseBetween(byte[] file, ReadOnlySpan<byte> start, ReadOnlySpan<byte> end)
    {
        var erased = false;
        for (var from = 0; file.AsSpan(from).IndexOf(start) is var first and >= 0;)
        {
            var length = file.AsSpan(from + first).IndexOf(end);
            if (length < 0)
            {
                break; // IsClean finds what is left.
            }

            file.AsSpan(from + first, length + end.Length).Fill((byte)' ');
            from += first + length + end.Length;
            erased = true;
        }

        return erased;
    }

    /// <summary>
    /// Clears a JPEG's segments that only describe the picture (XMP, IPTC, comments, and what else a program put there), and
    /// everything behind its end. Kept are the picture's own, the colour profile, and EXIF.
    /// </summary>
    private static bool EraseJpeg(byte[] file)
    {
        var pieces = JpegStructure.Parse(file);
        var erased = false;
        foreach (var piece in pieces.Where(p => p.Marker is (>= 0xE0 and <= 0xEF) or 0xFE && p.Length > 4))
        {
            var payload = file.AsSpan(piece.Start + 4, piece.Length - 4);
            if (!IsNeeded(piece.Marker, payload))
            {
                erased |= Clear(payload);
            }
        }

        var end = pieces.Count > 0 ? pieces[^1].Start + pieces[^1].Length : 2;
        while (file[end] == 0xFF)
        {
            end++;
        }

        return erased | Clear(file.AsSpan(end + 1)); // `end` is the end marker's second byte.
    }

    private static bool IsNeeded(byte marker, ReadOnlySpan<byte> payload) => marker switch
    {
        0xE0 or 0xEE => true, // JFIF, and Adobe's colour transform
        0xE1 => payload.StartsWith("Exif\0\0"u8),
        0xE2 => payload.StartsWith("ICC_PROFILE\0"u8),
        _ => false,
    };

    private static bool Clear(Span<byte> bytes)
    {
        if (!bytes.ContainsAnyExcept((byte)0))
        {
            return false;
        }

        bytes.Clear();
        return true;
    }
}
