// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>Who may read a clip's bytes, poster and HLS files: members, share links, and visitors by the uploader's consent.</summary>
public partial class BetaVideoService
{
    /// <summary>
    /// The clip for this caller: as a member or by the share token (<see cref="AccessibleVideos"/>), and failing that as a
    /// visitor of a public wall, who may watch a clip only when its uploader allows sharing their info
    /// (<see cref="Blocwerk.Core.Public.PublicVideoAccess"/>). Nobody signed in and no token is refused as before, unless
    /// the clip is one a visitor may watch. The member query never runs without a user: an empty user id would open it.
    /// </summary>
    private async Task<IQueryable<BetaVideo>> ReadableAsync(BlocwerkDbContext db, Guid videoId, string? shareToken)
    {
        var anonymous = false;
        db.CurrentUserId = Guid.Empty;
        if (string.IsNullOrEmpty(shareToken))
        {
            try
            {
                db.CurrentUserId = (await currentUserService.GetCurrentUserAsync()).Id;
            }
            catch (UnauthorizedAccessException) when (publicAccess is not null)
            {
                anonymous = true;
            }
        }

        if (!anonymous)
        {
            var granted = AccessibleVideos(db, videoId, shareToken);
            if (publicAccess is null || await granted.AnyAsync())
            {
                return granted;
            }
        }

        if (publicAccess is not null && await publicAccess.MayWatchAsync(videoId))
        {
            db.CurrentUserId = Guid.Empty;
            return db.BetaVideos.AsNoTracking().Where(v => v.Id == videoId);
        }

        return anonymous ? throw new UnauthorizedAccessException() : db.BetaVideos.AsNoTracking().Where(_ => false);
    }
}
