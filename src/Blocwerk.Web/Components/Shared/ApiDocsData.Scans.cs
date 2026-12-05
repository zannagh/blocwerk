// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The companion app's 3D scan package upload (docs/scan-package.md).</summary>
internal static partial class ApiDocsData
{
    private const string ScanState =
        "{\n  \"scanId\": \"<guid>\",\n  \"wallId\": \"<guid>\",\n  \"status\": \"uploading\",\n  \"stage\": \"…\","
        + "\n  \"missing\": [ \"video/seg0-000.mov\", \"raw/imu-gyro.csv\" ],"
        + "\n  \"totalFiles\": 9035,\n  \"totalBytes\": 5256000000,\n  \"receivedBytes\": 0\n}";

    private static ApiSurfaceDoc WallScanSurface => new(
        "3D scan upload",
        "Sends a 3D scan package: begin with manifest.json, put each missing file, commit. Only walls with \"3D scan "
            + "updates\" switched on take one (409 otherwise, at the begin, every put and the commit). For the wall's owner, "
            + "admins and moderators, and administrators of the installation. Each call is safe to repeat; to resume, begin "
            + "again with the same manifest and send what it lists as missing.",
        "User key with write access",
        new[]
        {
            new ApiEndpointDoc(
                "POST",
                "/api/walls/{wallId}/scans",
                "Begin or resume a scan with its manifest.json as the body.",
                [WallParam],
                "// manifest.json, schema blocwerk-scan/1",
                ScanState,
                "At most 64 MiB of manifest and 14 GiB of files and rawFiles together (both are settings of the "
                    + "installation). The manifest is stored as sent, fields the server does not read included."),
            new ApiEndpointDoc(
                "PUT",
                "/api/walls/{wallId}/scans/{scanId}/files/{name}",
                "Send one file listed in files or rawFiles as the raw body.",
                [WallParam, ScanIdParam, new("name", "path", "The name in the manifest, e.g. raw/imu-gyro.csv.")],
                null,
                "{\n  \"scanId\": \"<guid>\",\n  \"name\": \"raw/imu-gyro.csv\",\n  \"bytes\": 7113308,\n  \"status\": \"received\"\n}",
                "Size and SHA-256 are checked against the manifest (422, or 413 when longer). Sent whole, an interrupted file "
                    + "starts again. With Content-Range: bytes start-end/total and X-Chunk-SHA256 it is one chunk of at most 32 MiB, starting where "
                    + "the server's bytes end (409 otherwise); the answer then carries receivedBytes and status partial or "
                    + "received, and the last chunk checks the whole file's SHA-256. GET on the same path says how much "
                    + "arrived. Video pieces up to 512 MiB, raw files and the mesh up to 512 MiB, depth "
                    + "and confidence maps up to 2 MiB, photos (photos/*.heic or *.jpg, named in panelPhotos) up to 30 MiB."),
            new ApiEndpointDoc(
                "PUT",
                "/api/walls/{wallId}/scans/{scanId}/packs",
                "Send many small files in one request: 8 bytes (big-endian) with the index's length, the JSON index "
                    + "[{name, offset, bytes, sha256}], then the files back to back.",
                [WallParam, ScanIdParam],
                null,
                "{\n  \"scanId\": \"<guid>\",\n  \"received\": [\"depth/d000001.png\", \"confidence/d000001.png\"]\n}",
                "Each file is checked as a one-file upload is; files held already are read past. Files up to 16 MiB, "
                    + "at most 4096 and 64 MiB (maxPackBytes in the state) a pack. 400 for an invalid index (nothing kept), "
                    + "422 naming files that did not match (the others are kept)."),
            new ApiEndpointDoc(
                "POST",
                "/api/walls/{wallId}/scans/{scanId}/commit",
                "Mark the scan received once every file arrived.",
                [WallParam, ScanIdParam],
                "{}",
                "// the state, with status \"received\"",
                "409 with the missing files in problems."),
            new ApiEndpointDoc(
                "GET",
                "/api/walls/{wallId}/scans/{scanId}",
                "The upload's state.",
                [WallParam, ScanIdParam],
                null,
                ScanState),
        });

    private static ApiParamDoc ScanIdParam => new("scanId", "path", "The manifest's scanId.");
}
