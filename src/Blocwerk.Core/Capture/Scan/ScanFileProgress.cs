// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// How much of one file the server holds: all of it (<see cref="Received"/>), the first <paramref name="ReceivedBytes"/>
/// of a chunked upload (<see cref="Partial"/>, resume from there; all of the bytes but not checked yet when it equals
/// <paramref name="Bytes"/>: send the last chunk again), or nothing (<see cref="Missing"/>).
/// </summary>
/// <param name="ScanId">The scan.</param>
/// <param name="Name">The file's name in the manifest.</param>
/// <param name="Bytes">The file's size in the manifest.</param>
/// <param name="ReceivedBytes">The bytes held, from the start of the file.</param>
/// <param name="Status">One of the constants below.</param>
public sealed record ScanFileProgress(Guid ScanId, string Name, long Bytes, long ReceivedBytes, string Status)
{
    public const string Missing = "missing";

    public const string Partial = "partial";

    public const string Received = "received";

    public static ScanFileProgress Of(Guid scanId, string name, long bytes, long held) =>
        new(scanId, name, bytes, held, held >= bytes ? Received : held > 0 ? Partial : Missing);
}
