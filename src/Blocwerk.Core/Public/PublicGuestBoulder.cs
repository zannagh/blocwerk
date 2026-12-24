// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// What a guest of a public wall is shown on one boulder: its comments and activity, by people as this visit shows them
/// (<see cref="GuestCast"/>), and the beta videos of people who share their info. It carries no id of a person, a comment
/// or an entry, and no time of day.
/// </summary>
/// <param name="Comments">The comments, oldest first.</param>
/// <param name="Videos">The ready beta videos of members who share, newest first.</param>
/// <param name="Activity">The newest activity on this boulder, as on the wall page.</param>
public sealed record PublicGuestBoulder(
    IReadOnlyList<GuestComment> Comments, IReadOnlyList<PublicVideo> Videos, IReadOnlyList<PublicGuestActivity> Activity)
{
    /// <summary>The most comments and the most clips a guest is shown.</summary>
    public const int Most = 20;

    /// <summary>Gets nothing: what a boulder that is not public has.</summary>
    public static PublicGuestBoulder None { get; } = new([], [], []);

    /// <summary>Reads one published, unarchived boulder of the wall; anything else has nothing.</summary>
    /// <param name="db">An ordinary context (consent is not read on a public-only one).</param>
    /// <param name="wallId">The wall, already granted as public by the caller.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="cast">The people as this visit shows them.</param>
    /// <param name="shown">Receives the rows behind the content.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The content.</returns>
    public static async Task<PublicGuestBoulder> LoadAsync(
        BlocwerkDbContext db, Guid wallId, Guid boulderId, GuestCast cast, GuestShownRows shown, CancellationToken ct = default)
    {
        var reported = GuestReports.Open(db, ReportTargetKind.Boulder);
        if (!await db.Boulders.AnyAsync(b => b.Id == boulderId && b.WallId == wallId && !b.IsDraft && !b.IsArchived && !reported.Contains(b.Id), ct))
        {
            return None;
        }

        return new PublicGuestBoulder(
            await CommentsAsync(db, wallId, boulderId, cast, shown, ct),
            await VideosAsync(db, boulderId, cast, shown, ct),
            await PublicGuestPeople.ActivityAsync(db, wallId, cast, boulderId, shown, ct));
    }

    private static async Task<List<GuestComment>> CommentsAsync(
        BlocwerkDbContext db, Guid wallId, Guid boulderId, GuestCast cast, GuestShownRows shown, CancellationToken ct)
    {
        var named = cast.Named;
        var told = cast.Told;
        var reported = GuestReports.Open(db, ReportTargetKind.Comment);

        // Without the row no comment of anybody unnamed is shown. Each person's own moment is compared below, so the most
        // that are shown are counted after it.
        var from = await GuestStartQuery.ForCommentsAsync(db, wallId, ct);
        var rows = (await db.BoulderComments.AsNoTracking()
            .Where(c => c.BoulderId == boulderId && !reported.Contains(c.Id))
            .Where(c => named.Contains(c.UserId) || (told.Contains(c.UserId) && c.CreatedAt >= from))
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .Select(c => new { c.Id, c.UserId, c.Text, c.CreatedAt })
            .ToListAsync(ct))
            .Where(c => cast.MayRead(c.UserId, c.CreatedAt, from))
            .Take(Most)
            .ToList();
        shown.Comments.UnionWith(rows.Select(c => c.Id));
        return rows
            .Select(c => (Row: c, Author: cast.Of(c.UserId)!))
            .Select(c => new GuestComment(c.Author, cast.Clean(c.Row.Text, c.Author), DateOnly.FromDateTime(c.Row.CreatedAt.UtcDateTime)))
            .ToList();
    }

    private static async Task<List<PublicVideo>> VideosAsync(BlocwerkDbContext db, Guid boulderId, GuestCast cast, GuestShownRows shown, CancellationToken ct)
    {
        var named = cast.Named;
        var reported = GuestReports.Open(db, ReportTargetKind.BetaVideo);
        var rows = await db.BetaVideos.AsNoTracking()
            .Where(v => v.BoulderId == boulderId && v.EncodingStatus == BetaVideoEncodingStatus.Ready && v.MetadataRemovedAt != null && named.Contains(v.UploadedByUserId) && !reported.Contains(v.Id))
            .OrderByDescending(v => v.CreatedAt).ThenBy(v => v.Id)
            .Take(Most)
            .Select(v => new { v.Id, v.UploadedByUserId, HasThumbnail = v.Thumbnail != null })
            .ToListAsync(ct);
        shown.Videos.UnionWith(rows.Select(v => v.Id));

        // A guest page has no pictures of people, so no avatar handle.
        return rows.Select(v => new PublicVideo(v.Id, new VisitorIdentity(cast.Of(v.UploadedByUserId)!.Name, false, null), v.HasThumbnail)).ToList();
    }
}
