// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Retention;

/// <summary>One scan with something to delete, and when.</summary>
/// <param name="ScanId">The scan.</param>
/// <param name="WallId">Its wall.</param>
/// <param name="WallName">The wall's name.</param>
/// <param name="ReceivedAt">When the package arrived.</param>
/// <param name="Unprocessed">Never turned into an update that was applied or discarded: its admins are warned first.</param>
/// <param name="RemovesScan">The whole scan goes; otherwise only its raw files (its point cloud and history stay).</param>
/// <param name="DeletesAt">The earliest time it goes.</param>
/// <param name="WarnFrom">When the warning is due (unprocessed scans).</param>
/// <param name="WarnedAt">When the admins were warned, if they were since the scan last changed.</param>
/// <param name="RawBytes">The raw files' size on disk.</param>
/// <param name="Resumes">An interrupted delete of the raw files, finished by the next run.</param>
public sealed record ScanRetentionItem(
    Guid ScanId,
    Guid WallId,
    string WallName,
    DateTimeOffset? ReceivedAt,
    bool Unprocessed,
    bool RemovesScan,
    DateTimeOffset DeletesAt,
    DateTimeOffset? WarnFrom,
    DateTimeOffset? WarnedAt,
    long RawBytes,
    bool Resumes = false);
