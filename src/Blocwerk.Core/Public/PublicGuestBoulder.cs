// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// What a guest of a public wall is shown on one boulder of the people who share their info: their comments, their ready
/// beta videos and their activity. Like <see cref="PublicGuestPeople"/>, every query starts from the sharing members (and
/// the viewer's blocks), so no comment, clip, entry, id or number of anyone else is read; the page draws the same made-up
/// rows for them on every boulder.
/// </summary>
/// <param name="Comments">The comments of members who share, oldest first: name and text, no id and no time.</param>
/// <param name="Videos">Their ready beta videos, newest first.</param>
/// <param name="Activity">Their newest activity on this boulder, as on the wall page.</param>
public sealed record PublicGuestBoulder(
    IReadOnlyList<PublicComment> Comments, IReadOnlyList<PublicVideo> Videos, IReadOnlyList<PublicGuestActivity> Activity)
{
    /// <summary>The most comments and the most clips a guest is shown.</summary>
    public const int Most = 20;

    /// <summary>Gets nothing: what a boulder that is not public has.</summary>
    public static PublicGuestBoulder None { get; } = new([], [], []);

    /// <summary>Reads one published, unarchived boulder of the wall; anything else has nothing.</summary>
    /// <param name="db">An ordinary context (consent is not read on a public-only one).</param>
    /// <param name="wallId">The wall, already granted as public by the caller.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="viewerId">The signed-in guest, whose blocks apply in both directions, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The content of the members who share.</returns>
    public static async Task<PublicGuestBoulder> LoadAsync(
        BlocwerkDbContext db, Guid wallId, Guid boulderId, Guid? viewerId = null, CancellationToken ct = default)
    {
        if (!await db.Boulders.AnyAsync(b => b.Id == boulderId && b.WallId == wallId && !b.IsDraft && !b.IsArchived, ct))
        {
            return None;
        }

        var sharing = PublicGuestPeople.Sharing(db, wallId, viewerId);
        var comments = await db.BoulderComments.AsNoTracking().Where(c => c.BoulderId == boulderId)
            .Join(
                sharing,
                c => c.UserId,
                u => u.Id,
                (c, u) => new { c.Id, c.Text, c.CreatedAt, u.DisplayName, u.CustomDisplayName })
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .Take(Most)
            .ToListAsync(ct);
        var videos = await db.BetaVideos.AsNoTracking()
            .Where(v => v.BoulderId == boulderId && v.EncodingStatus == BetaVideoEncodingStatus.Ready)
            .Join(
                sharing,
                v => v.UploadedByUserId,
                u => u.Id,
                (v, u) => new { v.Id, v.CreatedAt, HasThumbnail = v.Thumbnail != null, u.DisplayName, u.CustomDisplayName })
            .OrderByDescending(v => v.CreatedAt).ThenBy(v => v.Id)
            .Take(Most)
            .ToListAsync(ct);
        return new PublicGuestBoulder(
            comments.Select(c => new PublicComment(Named(c.DisplayName, c.CustomDisplayName), null, c.Text, null, null)).ToList(),
            videos.Select(v => new PublicVideo(v.Id, Named(v.DisplayName, v.CustomDisplayName), v.HasThumbnail)).ToList(),
            await PublicGuestPeople.ActivityAsync(db, wallId, viewerId, boulderId, ct));
    }

    // Somebody who shares is shown under their own name; a guest page has no pictures of people, so no avatar handle.
    private static VisitorIdentity Named(string? name, string? custom) => new(PublicGuestPeople.Name(name, custom), false, null);
}
