// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// Whether a visitor of a public wall may watch a beta video: only a clip on a published, unarchived boulder of a public
/// wall (asked of a public-only context, so a private wall, a draft and a missing clip answer alike), and only when the
/// person who uploaded it is still a member of the wall and allows sharing their info
/// (<see cref="PublicSharingConsent"/>), and only once the clip is ready and its file known to be free of what the
/// phone wrote into it (see <see cref="BetaVideoGrants"/>). A clip is reached by its random id, without a visit token; that is decided, and the rule is checked on every
/// request. Every other clip is left out
/// of everything a visitor can reach: its file, its poster and its HLS files answer as if it did not exist. Somebody
/// signed in gets no clip of a person they blocked or who blocked them, as the pages that list the clips leave it out.
/// </summary>
/// <param name="people">Ordinary contexts, for the clip's uploader and their consent.</param>
/// <param name="publicReads">Public-only contexts, for the boulder.</param>
/// <param name="budget">
/// The caller's per-address budget: every read that comes this way is a visitor's (no token, a token that opened
/// nothing, or somebody who is no member), and is counted before this check's own queries; with the instance switch off
/// nothing is. (A token that opened nothing, or a signed-in caller, already cost the member or share-token query before
/// this, by design.) A kiosk or visitor-link session is counted only for a clip that is not on its own wall, so its count
/// comes after the one query that finds the clip's wall.
/// </param>
public sealed class PublicVideoAccess(RootDbContextFactory people, PublicOnlyDbContextFactory publicReads, IVisitorReadBudget? budget = null)
{
    /// <summary>True when a visitor may watch <paramref name="videoId"/>.</summary>
    /// <param name="videoId">The clip.</param>
    /// <param name="viewerId">The signed-in caller, whose blocks apply in both directions, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether the clip is on a public wall and its uploader shares their info.</returns>
    /// <exception cref="VisitorReadLimitedException">The caller's budget is used up.</exception>
    public async Task<bool> MayWatchAsync(Guid videoId, Guid? viewerId = null, CancellationToken ct = default)
    {
        // With the instance switch off there are no visitors: no query at all, so a caller with nothing is refused as
        // cheaply as before public walls.
        if (publicReads.Closed)
        {
            return false;
        }

        var ownWall = budget?.OwnWallId;
        if (ownWall is null)
        {
            Take();
        }

        await using var db = people.CreateDbContext();
        var clip = await db.BetaVideos.AsNoTracking()
            .Where(v => v.Id == videoId && v.EncodingStatus == BetaVideoEncodingStatus.Ready && v.MetadataRemovedAt != null)
            .Select(v => new { v.BoulderId, v.UploadedByUserId, v.Boulder.WallId })
            .FirstOrDefaultAsync(ct);
        if (ownWall is { } own && clip?.WallId != own)
        {
            Take();
        }

        // Withheld while a report about it is open, as on the guest pages.
        if (clip is null
            || await GuestReports.Open(db, ReportTargetKind.BetaVideo).ContainsAsync(videoId, ct)
            || !(await db.WallMembers.AnyAsync(m => m.WallId == clip.WallId && m.UserId == clip.UploadedByUserId, ct)
                || await GymWallAccess.RoleAsync(db, clip.WallId, clip.UploadedByUserId, ct) is not null)
            || !await PublicSharingConsent.SharesAsync(db, clip.UploadedByUserId, ct)
            || (viewerId is { } viewer && await db.UserBlocks.AnyAsync(
                b => (b.BlockerId == viewer && b.BlockedId == clip.UploadedByUserId)
                    || (b.BlockerId == clip.UploadedByUserId && b.BlockedId == viewer),
                ct)))
        {
            return false;
        }

        await using var publicDb = publicReads.CreateDbContext();
        return await publicDb.Boulders.AnyAsync(b => b.Id == clip.BoulderId, ct);
    }

    private void Take()
    {
        if (budget?.TryTake() == false)
        {
            throw new VisitorReadLimitedException();
        }
    }
}
