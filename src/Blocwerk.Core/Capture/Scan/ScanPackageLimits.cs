// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The ceilings of one scan package. The app writes about 370–385 MB a minute (4K video, depth, raw streams), so these
/// leave room for a 30 minute recording (about 12 GB). The package and manifest sizes are instance settings
/// (<see cref="ScanUploadOptions"/>); the rest is fixed.
/// </summary>
public static class ScanPackageLimits
{
    /// <summary>The only schema this server reads.</summary>
    public const string SchemaV1 = "blocwerk-scan/1";

    /// <summary>
    /// The default of <see cref="ScanUploadOptions.MaxManifestBytes"/>. The manifest carries one record per video frame,
    /// about 435 bytes each as the app writes them: 12.3 MB for 15 minutes at 30 fps, about 50 MB for 30 minutes at
    /// 60 fps. A begin reads the whole manifest into memory.
    /// </summary>
    public const long DefaultMaxManifestBytes = 64L * 1024 * 1024;

    /// <summary>Video, depth, confidence, mesh and photo files. 30 minutes with depth at 10 Hz are about 36 100.</summary>
    public const int MaxFiles = 40_000;

    /// <summary>Entries of <see cref="ScanManifest.RawFiles"/>; the app writes six.</summary>
    public const int MaxRawFiles = 64;

    /// <summary>The default of <see cref="ScanUploadOptions.MaxPackageBytes"/>: all files and raw files together.</summary>
    public const long DefaultMaxPackageBytes = 14L * 1024 * 1024 * 1024;

    /// <summary>One HEVC piece (about 60 s of 4K, which the app writes at 225 to 350 MB).</summary>
    public const long MaxVideoFileBytes = 512L * 1024 * 1024;

    /// <summary>
    /// The most one chunk of a chunked upload may carry. A chunk is its own request, so on a slow line each stays far
    /// under a proxy's time limit (32 MiB take under 5 minutes at 1 Mbit/s).
    /// </summary>
    public const long MaxChunkBytes = 32L * 1024 * 1024;

    /// <summary>
    /// The most the files of one pack may add up to (<c>PUT …/packs</c>): small files sent together, so a scan of 24 000
    /// maps goes up in about a hundred requests instead of 24 000.
    /// </summary>
    public const long MaxPackBytes = 64L * 1024 * 1024;

    /// <summary>The largest file a pack may carry; larger ones go on their own (or in chunks).</summary>
    public const long MaxPackedFileBytes = 16L * 1024 * 1024;

    /// <summary>The most files one pack may carry.</summary>
    public const int MaxPackFiles = 4096;

    /// <summary>The most a pack's index may take (about 120 bytes a file).</summary>
    public const int MaxPackIndexBytes = 1024 * 1024;

    /// <summary>A depth or confidence PNG (256 × 192 at 16 bit is under 100 kB raw).</summary>
    public const long MaxDepthFileBytes = 2L * 1024 * 1024;

    public const long MaxMeshBytes = 512L * 1024 * 1024;

    /// <summary>One raw stream. The largest the app writes (device motion at 100 Hz) is about 55 MB in 30 minutes.</summary>
    public const long MaxRawFileBytes = 512L * 1024 * 1024;

    /// <summary>One photo taken with the scan (a 48 MP HEIC is about 5–15 MB).</summary>
    public const long MaxPhotoFileBytes = 30L * 1024 * 1024;

    /// <summary>Photos in one package (<c>photos/</c>), each named once by <see cref="ScanManifest.PanelPhotos"/>.</summary>
    public const int MaxPhotos = 20;

    /// <summary>The furthest a photo's panel may lie from the wall's centre panel, in columns or rows.</summary>
    public const int MaxPanelOffset = 100;

    /// <summary>30 minutes at 60 frames per second, with some room.</summary>
    public const int MaxFrames = 120_000;

    public const int MaxDepthFrames = 36_000;

    public const int MaxSegments = 64;

    /// <summary>The longest one segment may span on the session clock: 30 minutes of recording with room to spare.</summary>
    public const double MaxDurationSeconds = 60 * 60;

    /// <summary>The smallest video frame taken: 1280×720 (16:9) or 1280×960 (4:3).</summary>
    public const int MinVideoWidth = 1280;

    public const int MinVideoHeight = 720;

    /// <summary>The largest video frame taken: 3840×2160 (16:9) or 2880×2160 (4:3).</summary>
    public const int MaxVideoWidth = 3840;

    public const int MaxVideoHeight = 2160;

    /// <summary>The most named bins a coverage summary may carry.</summary>
    public const int MaxCoverageBins = 32;

    /// <summary>The furthest a wall box reaches in front of or behind its plane (overhangs, a roof), in metres.</summary>
    public const double MaxWallBoxReachMeters = 20;

    public const int MaxDepthSide = 1024;

    /// <summary>The cap of one file by its folder in the package.</summary>
    public static long MaxBytesOf(string name) => ScanFileNames.KindOf(name) switch
    {
        ScanFileKind.Video => MaxVideoFileBytes,
        ScanFileKind.Mesh => MaxMeshBytes,
        ScanFileKind.Raw => MaxRawFileBytes,
        ScanFileKind.Photo => MaxPhotoFileBytes,
        _ => MaxDepthFileBytes,
    };
}
