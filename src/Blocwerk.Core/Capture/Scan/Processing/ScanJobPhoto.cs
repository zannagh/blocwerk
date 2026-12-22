// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>A panel photo of a scan job (<c>job.json</c>'s <c>photos[]</c>).</summary>
/// <param name="File">The numbered name the runner knows it by, <c>photos/p01.heic</c> (<see cref="ScanPhotoNames"/>); in jobs from before that, the uploaded one.</param>
/// <param name="Name">The name without folder and extension (<c>p01</c>): the photo's key in the result.</param>
/// <param name="Col">The panel's column ((0, 0) the centre panel, columns to the right).</param>
/// <param name="Row">The panel's row (rows downwards).</param>
/// <param name="Original">The uploaded name. Only the server's copy of the job has it, and jobs from before the numbered names do not.</param>
public sealed record ScanJobPhoto(string File, string Name, int Col, int Row, string? Original = null)
{
    /// <summary>The name the photo was uploaded with, for people.</summary>
    public string Uploaded => Original ?? File;
}
