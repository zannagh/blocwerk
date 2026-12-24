// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The people a guest of a public wall is shown: by name who shares their info, and what went on lately. Whoever does not
/// share appears in the activity under this visit's made-up name, and is not in the member list: that would tell how many
/// they are.
/// </summary>
/// <param name="Members">The names of the members who share, in name order.</param>
/// <param name="Activity">The newest activity on public boulders, newest first.</param>
public sealed record PublicGuestPeople(IReadOnlyList<string> Members, IReadOnlyList<PublicGuestActivity> Activity)
{
    /// <summary>The most activity rows a guest is shown.</summary>
    public const int ActivityRows = 5;

    // An entry names no comment, so some are read in vain: those whose own comment is gone while another one stands.
    private const int Candidates = 40;

    // What one member did on a boulder, alone. Never an entry about the wall, its holds or a second member.
    private static readonly ActivityType[] Shown =
        [ActivityType.BoulderCreated, ActivityType.BoulderRevised, ActivityType.CommentAdded, ActivityType.BetaVideoUploaded, ActivityType.AttemptLogged];

    // A comment's entry is written right after the comment.
    private static readonly TimeSpan SameMoment = TimeSpan.FromMinutes(1);

    /// <summary>Gets nobody.</summary>
    public static PublicGuestPeople None { get; } = new([], []);

    /// <summary>The members who share and what everybody did lately on the wall's published, unarchived boulders.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="cast">The people as this visit shows them.</param>
    /// <param name="shown">Receives the entries behind the rows.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The people.</returns>
    public static async Task<PublicGuestPeople> LoadAsync(BlocwerkDbContext db, Guid wallId, GuestCast cast, GuestShownRows shown, CancellationToken ct = default) =>
        new(
            cast.Named.Select(id => cast.Of(id)!.Name).Order(StringComparer.OrdinalIgnoreCase).ToList(),
            await ActivityAsync(db, wallId, cast, null, shown, ct));

    /// <summary>The newest activity on the wall's public boulders or on one of them.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="cast">The people as this visit shows them.</param>
    /// <param name="boulderId">One boulder, or null for the whole wall.</param>
    /// <param name="shown">Receives the entries behind the rows.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The rows, newest first.</returns>
    public static async Task<IReadOnlyList<PublicGuestActivity>> ActivityAsync(
        BlocwerkDbContext db, Guid wallId, GuestCast cast, Guid? boulderId, GuestShownRows shown, CancellationToken ct = default)
    {
        var rows = await Showable(db, wallId, cast, boulderId, await GuestStartQuery.ReadAsync(db, ct))
            .OrderByDescending(a => a.Timestamp).ThenBy(a => a.Id)
            .Take(Candidates)
            .Select(a => new
            {
                a.Id, a.Type, a.Timestamp, a.UserId, a.BoulderId, Boulder = a.Boulder!.Name, a.Boulder.Grade, a.Boulder.CustomRule,
                Tick = a.Attempt == null ? null : (AttemptType?)a.Attempt.Type, Climbed = a.Attempt == null ? null : (DateTimeOffset?)a.Attempt.Timestamp,
            })
            .ToListAsync(ct);
        var comments = await CommentsAsync(db, wallId, cast, rows.Where(a => a.Type == ActivityType.CommentAdded).Select(a => a.BoulderId!.Value).Distinct().ToList(), ct);
        var kept = rows
            .Where(a => a.Type != ActivityType.CommentAdded || comments[(a.BoulderId!.Value, a.UserId)].Any(c => IsOf(c.At, a.Timestamp)))

            // Who set or revised "Annas Dach" is told by its name, so no made-up name is said to have done it.
            .Where(a => a.Type is not (ActivityType.BoulderCreated or ActivityType.BoulderRevised) || !cast.Of(a.UserId)!.MadeUp || !cast.IsTelling(a.Boulder, a.CustomRule))
            .Take(ActivityRows)
            .ToList();
        shown.Entries.UnionWith(kept.Select(a => a.Id));
        shown.Comments.UnionWith(kept.Where(a => a.Type == ActivityType.CommentAdded)
            .SelectMany(a => comments[(a.BoulderId!.Value, a.UserId)].Where(c => IsOf(c.At, a.Timestamp)).Select(c => c.Id)));
        shown.Videos.UnionWith(await ClipsAsync(db, kept.Where(a => a.Type == ActivityType.BetaVideoUploaded).Select(a => (a.BoulderId!.Value, a.UserId)).ToHashSet(), ct));
        return kept
            .Select(a => new PublicGuestActivity(
                a.Type, DateOnly.FromDateTime((a.Climbed ?? a.Timestamp).UtcDateTime), cast.Of(a.UserId)!, a.Type == ActivityType.AttemptLogged ? a.Tick : null, a.Boulder, a.Grade))
            .ToList();
    }

    private static bool IsOf(DateTimeOffset comment, DateTimeOffset entry) => (comment - entry).Duration() < SameMoment;

    private static IQueryable<ActivityLogEntry> Showable(BlocwerkDbContext db, Guid wallId, GuestCast cast, Guid? boulderId, DateTimeOffset from)
    {
        var named = cast.Named;
        var madeUp = cast.MadeUp;
        var told = cast.Told;
        var today = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        var reportedBoulders = GuestReports.Open(db, ReportTargetKind.Boulder);
        var reportedVideos = GuestReports.Open(db, ReportTargetKind.BetaVideo);
        var visible = db.Boulders.Where(b => b.WallId == wallId && !b.IsDraft && !b.IsArchived && !reportedBoulders.Contains(b.Id)).Select(b => (Guid?)b.Id);
        return db.ActivityLog.AsNoTracking()
            .Where(a => a.WallId == wallId && Shown.Contains(a.Type) && a.SubjectUserId == null && visible.Contains(a.BoulderId))
            .Where(a => boulderId == null || a.BoulderId == boulderId)
            .Where(a => named.Contains(a.UserId) || madeUp.Contains(a.UserId))

            // Left out here already, or on a wall with much talk they would fill the candidates and nothing else would show.
            .Where(a => a.Type != ActivityType.CommentAdded || named.Contains(a.UserId) || told.Contains(a.UserId))

            // The clips of whoever does not share stay with the members, and so does the fact that there are any.
            .Where(a => a.Type != ActivityType.BetaVideoUploaded || (named.Contains(a.UserId) && db.BetaVideos.Any(v =>
                v.BoulderId == a.BoulderId && v.UploadedByUserId == a.UserId && v.EncodingStatus == BetaVideoEncodingStatus.Ready && v.MetadataRemovedAt != null && !reportedVideos.Contains(v.Id))))

            // A climb without its attempt may have been deleted. Of somebody unnamed it shows from the next day on:
            // otherwise a guest who is watching would know who is at the wall right now. Of somebody named it shows if it was
            // logged since the start moment: before that, sharing did not include climbs.
            .Where(a => a.Type != ActivityType.AttemptLogged || (a.Attempt != null
                && ((named.Contains(a.UserId) && a.Timestamp >= from) || (madeUp.Contains(a.UserId) && a.Timestamp < today && a.Attempt.Timestamp < today))));
    }

    // The comments that may be mentioned and when they were written, by boulder and author: only those a guest may read.
    private static async Task<ILookup<(Guid Boulder, Guid Author), (Guid Id, DateTimeOffset At)>> CommentsAsync(
        BlocwerkDbContext db, Guid wallId, GuestCast cast, List<Guid> boulders, CancellationToken ct)
    {
        if (boulders.Count == 0)
        {
            return Enumerable.Empty<(Guid Id, DateTimeOffset At)>().ToLookup(_ => (Guid.Empty, Guid.Empty));
        }

        var from = await GuestStartQuery.ForCommentsAsync(db, wallId, ct);
        var reported = GuestReports.Open(db, ReportTargetKind.Comment);
        return (await db.BoulderComments.AsNoTracking()
                .Where(c => boulders.Contains(c.BoulderId) && !reported.Contains(c.Id))
                .Select(c => new { c.Id, c.BoulderId, c.UserId, c.CreatedAt })
                .ToListAsync(ct))
            .Where(c => cast.MayRead(c.UserId, c.CreatedAt, from))
            .ToLookup(c => (c.BoulderId, c.UserId), c => (c.Id, c.CreatedAt));
    }

    // The clips behind the rows about one: an entry does not say which clip it was, so all of that person's on the boulder.
    private static async Task<IEnumerable<Guid>> ClipsAsync(BlocwerkDbContext db, HashSet<(Guid Boulder, Guid Author)> rows, CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var boulders = rows.Select(r => r.Boulder).Distinct().ToList();
        var reported = GuestReports.Open(db, ReportTargetKind.BetaVideo);
        return (await db.BetaVideos.AsNoTracking()
                .Where(v => boulders.Contains(v.BoulderId) && v.EncodingStatus == BetaVideoEncodingStatus.Ready && v.MetadataRemovedAt != null && !reported.Contains(v.Id))
                .Select(v => new { v.Id, v.BoulderId, v.UploadedByUserId })
                .ToListAsync(ct))
            .Where(v => rows.Contains((v.BoulderId, v.UploadedByUserId)))
            .Select(v => v.Id);
    }
}
