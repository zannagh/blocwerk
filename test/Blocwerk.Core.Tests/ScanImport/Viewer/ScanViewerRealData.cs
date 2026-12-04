// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// A real processed scan, kept out of the repository (38 MB of tiles and mesh): the place3-pc <c>viewer/</c> folder and
/// the folder with its two panel photos (IMG_5230.jpg, IMG_5231.jpg). The tests that need them are skipped without both.
/// </summary>
internal static class ScanViewerRealData
{
    /// <summary>The <c>viewer/</c> folder (holds viewer.json).</summary>
    public const string ViewerVar = "BLOCWERK_TEST_SCAN_VIEWER";

    /// <summary>The folder with the panel photos the viewer folder was made for.</summary>
    public const string PhotosVar = "BLOCWERK_TEST_SCAN_PHOTOS";

    public const string SkipReason = $"Set {ViewerVar} (a scan's viewer/ folder) and {PhotosVar} (its photos) to run the real scan tests.";

    /// <summary>Gets the viewer folder, or null.</summary>
    public static string? Viewer => Existing(ViewerVar);

    /// <summary>Gets the photo folder, or null.</summary>
    public static string? Photos => Existing(PhotosVar);

    private static string? Existing(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } path && Directory.Exists(path) ? path : null;
}
