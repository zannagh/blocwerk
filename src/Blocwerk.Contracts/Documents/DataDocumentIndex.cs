// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>
/// <c>GET /api/walls/{w}/docs</c>: the caller's audience documents of the wall. A client fetches the docs whose sha
/// changed and replays the feed from <see cref="Cursor"/>, the oldest of the docs' cursors, so a write that one document
/// already reflects and another does not is replayed (replay is idempotent by id).
/// </summary>
/// <param name="Cursor">The minimum of the docs' cursors.</param>
/// <param name="Docs">One entry per kind the caller's audience is served, in <see cref="DataDocumentKinds.All"/> order: every kind, or the wall, holds and boulders only for a reader of a public wall with no other grant.</param>
/// <param name="RemovedPhotos">
/// The shas of wall photos that were removed for good: a client deletes every copy it keeps of them, in all sizes. Never
/// names a photo the wall still has. Left out while there are none.
/// </param>
public sealed record DataDocumentIndex(
    string Cursor, IReadOnlyList<DataDocumentEntry> Docs, IReadOnlyList<string>? RemovedPhotos = null);
