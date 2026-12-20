// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The people a guest of a public wall is shown as themselves: the wall's current members who share their info
/// (<see cref="PublicSharingConsent"/> is the only judge). Nobody else is read at all, not even to be counted: every
/// query here starts from the sharing members, so no row, name, id, time or number of anyone else leaves the database.
/// A signed-in guest is not shown a member they blocked or who blocked them, as on the boulder page; the filter runs in
/// the database too, so no id of either side is carried anywhere.
/// </summary>
/// <param name="Members">The names of the members who share, in name order.</param>
/// <param name="Activity">Their newest activity on public boulders, newest first.</param>
public sealed record PublicGuestPeople(IReadOnlyList<string> Members, IReadOnlyList<PublicGuestActivity> Activity)
{
    /// <summary>The most activity rows a guest is shown.</summary>
    public const int ActivityRows = 5;

    // What one member did on a boulder, alone, and what a visitor of that boulder is shown of them anyway: setting, a
    // comment, a video. Never an attempt, and never an entry about the wall, its holds or a second member.
    private static readonly ActivityType[] Shown =
        [ActivityType.BoulderCreated, ActivityType.BoulderRevised, ActivityType.CommentAdded, ActivityType.BetaVideoUploaded];

    /// <summary>Gets nobody.</summary>
    public static PublicGuestPeople None { get; } = new([], []);

    /// <summary>The names of the wall's members who share their info.</summary>
    /// <param name="db">An ordinary context (consent is not read on a public-only one).</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="viewerId">The signed-in guest, whose blocks apply in both directions, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The names, in name order.</returns>
    public static async Task<IReadOnlyList<string>> NamesAsync(BlocwerkDbContext db, Guid wallId, Guid? viewerId = null, CancellationToken ct = default) =>
        (await Sharing(db, wallId, viewerId).Select(u => new { u.DisplayName, u.CustomDisplayName }).ToListAsync(ct))
            .Select(u => Name(u.DisplayName, u.CustomDisplayName))
            .Where(n => n.Length > 0)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The members who share and what they did lately on the wall's published, unarchived boulders.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="viewerId">The signed-in guest, whose blocks apply in both directions, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The people.</returns>
    public static async Task<PublicGuestPeople> LoadAsync(BlocwerkDbContext db, Guid wallId, Guid? viewerId = null, CancellationToken ct = default) =>
        new(await NamesAsync(db, wallId, viewerId, ct), await ActivityAsync(db, wallId, viewerId, null, ct));

    /// <summary>The newest activity of the members who share, on the wall's public boulders or on one of them.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="viewerId">The signed-in guest, or null.</param>
    /// <param name="boulderId">One boulder, or null for the whole wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The rows, newest first.</returns>
    public static async Task<IReadOnlyList<PublicGuestActivity>> ActivityAsync(
        BlocwerkDbContext db, Guid wallId, Guid? viewerId, Guid? boulderId, CancellationToken ct = default)
    {
        var sharing = Sharing(db, wallId, viewerId);
        var visible = db.Boulders.Where(b => b.WallId == wallId && !b.IsDraft && !b.IsArchived).Select(b => (Guid?)b.Id);
        var rows = await db.ActivityLog.AsNoTracking()
            .Where(a => a.WallId == wallId && Shown.Contains(a.Type) && a.SubjectUserId == null && visible.Contains(a.BoulderId))
            .Where(a => boulderId == null || a.BoulderId == boulderId)

            // A comment or a video that was deleted or removed since takes its row along: the entry alone is no proof.
            .Where(a => a.Type != ActivityType.CommentAdded || db.BoulderComments.Any(c => c.BoulderId == a.BoulderId && c.UserId == a.UserId))
            .Where(a => a.Type != ActivityType.BetaVideoUploaded || db.BetaVideos.Any(v =>
                v.BoulderId == a.BoulderId && v.UploadedByUserId == a.UserId && v.EncodingStatus == BetaVideoEncodingStatus.Ready))
            .Join(sharing, a => a.UserId, u => u.Id, (a, u) => new { a.Type, a.Timestamp, u.DisplayName, u.CustomDisplayName })
            .OrderByDescending(a => a.Timestamp)
            .Take(ActivityRows)
            .ToListAsync(ct);
        return rows
            .Select(a => new PublicGuestActivity(a.Type, DateOnly.FromDateTime(a.Timestamp.UtcDateTime), Name(a.DisplayName, a.CustomDisplayName)))
            .Where(a => a.Name.Length > 0)
            .ToList();
    }

    internal static IQueryable<User> Sharing(BlocwerkDbContext db, Guid wallId, Guid? viewerId)
    {
        var members = db.WallMembers.AsNoTracking().Where(m => m.WallId == wallId).Select(m => m.UserId);
        var sharing = PublicSharingConsent.Sharing(db, db.Users.AsNoTracking().Where(u => members.Contains(u.Id)));
        return viewerId is { } viewer
            ? sharing.Where(u => !db.UserBlocks.Any(b => (b.BlockerId == viewer && b.BlockedId == u.Id) || (b.BlockerId == u.Id && b.BlockedId == viewer)))
            : sharing;
    }

    internal static string Name(string? name, string? custom) => (string.IsNullOrWhiteSpace(custom) ? name : custom)?.Trim() ?? string.Empty;
}
