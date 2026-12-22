// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// What a visit to a public wall is shown of a boulder's comments and beta videos. The answer is built on the server
/// without the hidden data: nothing here is hidden by the page. People are read on an ordinary context, on purpose (a
/// public-only context has none); the caller has checked on a public-only context that the boulder is one a visitor may
/// see. The rows are read without a viewer, so the skeletons are the same for everyone who looks: a signed-in visitor's
/// own blocks withhold only whole comments and clips of people who share their info, never a skeleton (a missing
/// skeleton would tell the blocker which pseudonym is the person they blocked). Whole comments are cleaned of the names
/// of everybody who does not share (<see cref="GuestTextCleaner"/>), as on the interactive page: read side by side, the
/// one would otherwise tell who a made-up name of the other is. Reported content waits for the decision.
/// </summary>
/// <remarks>
/// Known and accepted: comments stay in the order they were written and their number is visible, skeletons included, so
/// a position can be followed from one visit to the next although the pseudonym changes.
/// </remarks>
public static class PublicVisitContent
{
    /// <summary>The longest text of the narrowest skeleton, in characters.</summary>
    public const int ShortText = 40;

    /// <summary>The longest text of the middle skeleton, in characters.</summary>
    public const int MediumText = 140;

    /// <summary>The boulder's comments for a visit, oldest first. A comment whose author is no person of the wall is left out.</summary>
    /// <param name="db">An ordinary context; the read carries no viewer.</param>
    /// <param name="wallId">The boulder's wall.</param>
    /// <param name="boulderId">A boulder the visitor may see.</param>
    /// <param name="identities">The visit's identities (<see cref="VisitorIdentities.Assign"/>).</param>
    /// <param name="viewerId">The signed-in visitor, whose blocks withhold whole comments, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whole comments of people who share their info, skeletons of everyone else's.</returns>
    public static async Task<IReadOnlyList<PublicComment>> CommentsAsync(
        BlocwerkDbContext db, Guid wallId, Guid boulderId, IReadOnlyDictionary<Guid, VisitorIdentity> identities, Guid? viewerId, CancellationToken ct)
    {
        db.CurrentUserId = Guid.Empty;
        var blocked = await BlockedByAsync(db, viewerId, ct);
        var reported = GuestReports.Open(db, ReportTargetKind.Comment);
        var rows = await db.BoulderComments.AsNoTracking()
            .Where(c => c.BoulderId == boulderId && !reported.Contains(c.Id))
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .Select(c => new { c.Id, c.UserId, c.Text, c.CreatedAt })
            .ToListAsync(ct);
        var cast = GuestCast.OnlyNamed(await GuestPeopleQueries.LoadAsync(db, wallId, null, ct));
        return rows.Where(c => identities.ContainsKey(c.UserId))
            .Select(c => (Row: c, Author: identities[c.UserId]))

            // A block withholds a named person's comment from the one who blocked them. It never touches a skeleton.
            .Where(x => x.Author.Hidden || !blocked.Contains(x.Row.UserId))
            .Select(x => x.Author.Hidden
                ? new PublicComment(x.Author, null, null, null, SkeletonOf(x.Row.Text))
                : new PublicComment(x.Author, x.Row.Id, cast.Clean(x.Row.Text, new GuestIdentity(x.Author.Name, MadeUp: false)), x.Row.CreatedAt, null))
            .ToList();
    }

    /// <summary>The boulder's ready beta videos of people who share their info, newest first.</summary>
    /// <param name="db">An ordinary context; the read carries no viewer.</param>
    /// <param name="boulderId">A boulder the visitor may see.</param>
    /// <param name="identities">The visit's identities.</param>
    /// <param name="viewerId">The signed-in visitor, whose blocks apply, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The clips a visitor may watch; no trace of any other.</returns>
    public static async Task<IReadOnlyList<PublicVideo>> VideosAsync(
        BlocwerkDbContext db, Guid boulderId, IReadOnlyDictionary<Guid, VisitorIdentity> identities, Guid? viewerId, CancellationToken ct)
    {
        db.CurrentUserId = Guid.Empty;
        var blocked = await BlockedByAsync(db, viewerId, ct);
        var reported = GuestReports.Open(db, ReportTargetKind.BetaVideo);
        var rows = await db.BetaVideos.AsNoTracking()
            .Where(v => v.BoulderId == boulderId && !reported.Contains(v.Id) && v.EncodingStatus == BetaVideoEncodingStatus.Ready && v.MetadataRemovedAt != null)
            .OrderByDescending(v => v.CreatedAt).ThenBy(v => v.Id)
            .Select(v => new { v.Id, v.UploadedByUserId, HasThumbnail = v.Thumbnail != null })
            .ToListAsync(ct);
        return rows.Where(v => identities.TryGetValue(v.UploadedByUserId, out var author) && !author.Hidden && !blocked.Contains(v.UploadedByUserId))
            .Select(v => new PublicVideo(v.Id, identities[v.UploadedByUserId], v.HasThumbnail))
            .ToList();
    }

    // The people the signed-in visitor blocked. Read on its own, so the rows themselves are read the same for everyone.
    private static async Task<HashSet<Guid>> BlockedByAsync(BlocwerkDbContext db, Guid? viewerId, CancellationToken ct) =>
        viewerId is { } viewer
            ? (await db.UserBlocks.AsNoTracking().Where(b => b.BlockerId == viewer).Select(b => b.BlockedId).ToListAsync(ct)).ToHashSet()
            : [];

    /// <summary>The skeleton's width for a text: one of three, so the text's length is not told beyond that.</summary>
    /// <param name="text">The hidden text.</param>
    /// <returns>1, 2 or 3.</returns>
    public static int SkeletonOf(string text) => text.Length <= ShortText ? 1 : text.Length <= MediumText ? 2 : 3;
}
