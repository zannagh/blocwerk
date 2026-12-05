// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Receiving an iPhone scan package (companion app): begin with the manifest, put each missing file, commit. Re-running
/// any call is safe; a re-run begin answers with only the files still missing. Only the wall's owner, admins and
/// moderators, and administrators of the installation, may upload; never from a kiosk. Every wall takes scans. Throws
/// <see cref="ScanUploadException"/> for a refusal and <see cref="UnauthorizedAccessException"/> for a caller who may not.
/// </summary>
public interface IWallScanService
{
    /// <summary>
    /// Opens or resumes a scan from its <c>manifest.json</c>, which is stored exactly as given, unknown members included.
    /// Throws <see cref="System.Text.Json.JsonException"/> when it is not readable JSON.
    /// </summary>
    Task<ScanUploadState> BeginAsync(Guid wallId, string manifestJson, CancellationToken ct);

    /// <summary>
    /// The checks of a begin that need no manifest: the caller may upload to the wall, and the wall has "3D scan
    /// updates" on. The route runs them before it reads the manifest's body.
    /// </summary>
    Task EnsureMayBeginAsync(Guid wallId, CancellationToken ct);

    /// <summary>
    /// Takes one file as a stream, verified against the manifest's size and SHA-256 (and <paramref name="sha256"/>, when
    /// the caller sends it). A file already received is not read again. Answers with that file only; the files of one
    /// scan may be sent in parallel. Only the user who began the scan, or an administrator of the installation, may send.
    /// </summary>
    Task<ScanFileState> PutFileAsync(Guid wallId, Guid scanId, string name, string? sha256, long? length, Stream body, CancellationToken ct);

    /// <summary>
    /// Takes one chunk of a large file into its <c>.part</c> (it must start where the server's bytes end; a chunk the
    /// server already holds is answered without being read) and, with the last one, checks the whole file's SHA-256 and
    /// moves it into place.
    /// </summary>
    Task<ScanFileProgress> PutChunkAsync(
        Guid wallId, Guid scanId, string name, ScanChunk chunk, string? chunkSha256, long? length, Stream body, CancellationToken ct);

    /// <summary>
    /// Takes a pack of small files in one request (index, then the files' bytes back to back), each checked as a
    /// one-file upload is. Answers every file of the pack the server holds; 422 names the files that did not match.
    /// </summary>
    Task<ScanPackResult> PutPackAsync(Guid wallId, Guid scanId, long? length, Stream body, CancellationToken ct);

    /// <summary>How much of one file the server holds, to resume a chunked upload from there.</summary>
    Task<ScanFileProgress> GetFileAsync(Guid wallId, Guid scanId, string name, CancellationToken ct);

    /// <summary>Marks the scan received once every file is there; 409 with the missing files otherwise.</summary>
    Task<ScanUploadState> CommitAsync(Guid wallId, Guid scanId, CancellationToken ct);

    Task<ScanUploadState> GetAsync(Guid wallId, Guid scanId, CancellationToken ct);

    /// <summary>
    /// Removes a received scan with its files. Site admins only (<see cref="UnauthorizedAccessException"/> otherwise); 409
    /// for an upload still open, which retention removes.
    /// </summary>
    Task<bool> DeleteAsync(Guid wallId, Guid scanId, CancellationToken ct);

    /// <summary>True when the caller may <see cref="DeleteAsync"/>: an administrator of the installation, not on a kiosk.</summary>
    Task<bool> MayDeleteAsync(CancellationToken ct);

    /// <summary>The wall's ten most recent scans, newest first.</summary>
    Task<IReadOnlyList<WallScanSummary>> ListAsync(Guid wallId, CancellationToken ct);
}
