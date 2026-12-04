// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>
/// Before a scan is staged: every viewer photo at a place the update fills must have been made for exactly the bytes the
/// panel will keep there (the photo as staging stores it), or the update is refused before anything is stored.
/// </summary>
public static class ScanViewerPhotoCheck
{
    /// <summary>Throws when a viewer photo does not belong to the photo staged at its place.</summary>
    /// <param name="folder">The checked viewer folder.</param>
    /// <param name="panels">The photos about to be staged.</param>
    /// <exception cref="InvalidOperationException">A photo's tiles were made for other bytes.</exception>
    public static void EnsureMatches(ScanViewerFolder folder, IReadOnlyList<BigUpdatePhoto> panels)
    {
        foreach (var photo in folder.Manifest.Photos)
        {
            if (panels.FirstOrDefault(p => p.Col == photo.Col && p.Row == photo.Row) is not { } panel)
            {
                continue;
            }

            var stored = ContentHash.Of(StoredPhotoSanitizer.Sanitize(panel.Image));
            if (!ContentHash.Same(stored, ContentHash.FromHex(photo.PhotoSha256)))
            {
                throw new InvalidOperationException($"{ScanViewerImporter.OtherPhoto} ({photo.Name})");
            }
        }
    }
}
