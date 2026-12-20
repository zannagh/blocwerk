// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture;

/// <summary>
/// A texture re-render keeps the wall busy because a correction can share its texture files.
/// </summary>
internal static class CaptureRedoMarks
{
    /// <summary>What the admin is told when a correction or a new capture has to wait for one.</summary>
    public const string BusyMessage = "This wall's textures are being rendered again.";

    /// <summary>The captures of <paramref name="captures"/> that carry a re-render mark (translates to SQL).</summary>
    public static IQueryable<WallCapture> Redoing(IQueryable<WallCapture> captures) => captures.Where(c =>
        (c.TexturesJobId != null && c.TexturesJobId.StartsWith(CaptureTextureOutcome.RerenderMark)));

    /// <summary>Whether a capture of the wall carries a re-render mark.</summary>
    public static Task<bool> AnyOnWallAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default) =>
        Redoing(db.WallCaptures.Where(c => c.WallId == wallId)).AnyAsync(ct);
}
