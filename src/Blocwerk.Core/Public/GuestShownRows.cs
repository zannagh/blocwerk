// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The rows behind what an open guest page shows. The server keeps the ids so that the page notices when one of them is
/// removed or reported; they are never part of what the page is given.
/// </summary>
public sealed class GuestShownRows
{
    /// <summary>Gets the comments on the page, and those an activity row speaks of.</summary>
    public HashSet<Guid> Comments { get; } = [];

    /// <summary>Gets the clips on the page, and those an activity row speaks of.</summary>
    public HashSet<Guid> Videos { get; } = [];

    /// <summary>Gets the activity entries on the page.</summary>
    public HashSet<Guid> Entries { get; } = [];

    /// <summary>How many of them may not be shown any more. Three queries at most, whatever the wall's size.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The number.</returns>
    public async Task<int> GoneAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var comments = GuestReports.Open(db, ReportTargetKind.Comment);
        var videos = GuestReports.Open(db, ReportTargetKind.BetaVideo);
        return Comments.Count + Videos.Count + Entries.Count
            - (Comments.Count == 0 ? 0 : await db.BoulderComments.CountAsync(c => Comments.Contains(c.Id) && !comments.Contains(c.Id), ct))
            - (Videos.Count == 0 ? 0 : await db.BetaVideos.CountAsync(v => Videos.Contains(v.Id) && !videos.Contains(v.Id), ct))
            - (Entries.Count == 0 ? 0 : await db.ActivityLog.CountAsync(a => Entries.Contains(a.Id), ct));
    }
}
