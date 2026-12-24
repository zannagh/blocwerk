// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// Everybody around a public wall for <see cref="GuestVisit"/>: its members, its owner, the members of its gym, former
/// guests, and whoever else set, wrote or climbed there, since their names can stand in a comment too. Always three
/// queries, however many people there are.
/// </summary>
public static partial class GuestPeopleQueries
{
    /// <summary>Reads the people of a wall.</summary>
    /// <param name="db">An ordinary context (consent is not read on a public-only one).</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="viewerId">The signed-in guest, or null. Blocks in both directions leave out sharing members only: a made-up name that is missing would tell the viewer whose it is.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The people, shown or not.</returns>
    public static Task<IReadOnlyList<GuestPerson>> LoadAsync(BlocwerkDbContext db, Guid wallId, Guid? viewerId, CancellationToken ct) =>
        WithHiddenAsync(db, () => ReadAsync(db, wallId, viewerId, ct));

    // The name members see.
    internal static string Shown(string? name, string? custom) => (string.IsNullOrWhiteSpace(custom) ? name : custom)?.Trim() ?? string.Empty;

    private static async Task<IReadOnlyList<GuestPerson>> WithHiddenAsync(BlocwerkDbContext db, Func<Task<IReadOnlyList<GuestPerson>>> read)
    {
        // Hidden accounts too: they are never shown, but their names must not be read in a comment either. Whoever uses the
        // context next must not see them.
        var before = db.ShowHiddenAccounts;
        db.ShowHiddenAccounts = true;
        try
        {
            return await read();
        }
        finally
        {
            db.ShowHiddenAccounts = before;
        }
    }

    private static Task<IReadOnlyList<GuestPerson>> ReadAsync(BlocwerkDbContext db, Guid wallId, Guid? viewerId, CancellationToken ct)
    {
        var members = db.WallMembers.AsNoTracking().Where(m => m.WallId == wallId).Select(m => m.UserId);
        var boulders = db.Boulders.AsNoTracking().Where(b => b.WallId == wallId);
        var ids = boulders.Select(b => b.Id);
        var log = db.ActivityLog.AsNoTracking().Where(a => a.WallId == wallId);
        var wall = db.Walls.AsNoTracking().Where(w => w.Id == wallId);

        // From the wall's own rows: an open page asks this every few seconds, so it must not go through every user there is.
        var around = members
            .Union(wall.Select(w => w.OwnerId))
            .Union(db.GymMembers.Where(g => wall.Any(w => w.GymId == g.GymId)).Select(g => g.UserId))
            .Union(db.WallFormerGuests.Where(g => g.WallId == wallId).Select(g => g.UserId))
            .Union(boulders.Select(b => b.CreatedByUserId))
            .Union(db.BoulderSetters.Where(s => ids.Contains(s.BoulderId)).Select(s => s.UserId))
            .Union(db.BoulderComments.Where(c => ids.Contains(c.BoulderId)).Select(c => c.UserId))
            .Union(db.Attempts.Where(a => ids.Contains(a.BoulderId)).Select(a => a.UserId))
            .Union(log.Select(a => a.UserId))
            .Union(log.Where(a => a.SubjectUserId != null).Select(a => a.SubjectUserId!.Value));
        return PeopleAsync(db, around, members, viewerId, inSection: false, ct);
    }

    // Everybody in "around", of whom only "members" may be shown. Gyms and public walls each have their own consent.
    private static async Task<IReadOnlyList<GuestPerson>> PeopleAsync(
        BlocwerkDbContext db, IQueryable<Guid> around, IQueryable<Guid> members, Guid? viewerId, bool inSection, CancellationToken ct)
    {
        var ghost = GhostUser.Id;
        var unnamed = db.Users.Where(inSection ? GymSharingConsent.MayBeUnnamed : PublicSharingConsent.MayBeUnnamed).Select(u => u.Id);
        var rows = await db.Users.AsNoTracking()
            .Where(u => u.Id != ghost && around.Contains(u.Id))
            .OrderBy(u => u.Id)
            .Select(u => new { u.Id, u.DisplayName, u.CustomDisplayName, u.LoginUsername, u.Identifier, MayBeUnnamed = unnamed.Contains(u.Id), u.PublicWallNoticeFirstSeenAt, Member = members.Contains(u.Id), Gone = u.DeletedAt != null || u.SuspendedAt != null })
            .ToListAsync(ct);
        var shown = db.Users.AsNoTracking().Where(u => members.Contains(u.Id));
        var sharing = (await (inSection ? GymSharingConsent.Sharing(db, shown) : PublicSharingConsent.Sharing(db, shown)).Select(u => u.Id).ToListAsync(ct)).ToHashSet();
        var blocked = viewerId is { } viewer
            ? (await db.UserBlocks.AsNoTracking().Where(b => b.BlockerId == viewer || b.BlockedId == viewer)
                .Select(b => b.BlockerId == viewer ? b.BlockedId : b.BlockerId).ToListAsync(ct)).ToHashSet()
            : [];
        return rows.Select(u => new GuestPerson(
            u.Id,
            Shown(u.DisplayName, u.CustomDisplayName),
            new[] { u.DisplayName, u.CustomDisplayName, u.LoginUsername, Handle(u.Identifier) }.OfType<string>().Where(IsAName).ToList(),
            !u.Member || u.Gone || db.IsListedAsHidden(u.Id) ? GuestShowing.LeftOut
                : !sharing.Contains(u.Id) ? (u.MayBeUnnamed ? GuestShowing.MadeUp : GuestShowing.LeftOut)
                : blocked.Contains(u.Id) ? GuestShowing.LeftOut : GuestShowing.AsThemselves,
            u.PublicWallNoticeFirstSeenAt)).ToList();
    }

    // An account made with a password or since deleted has a word of the server's in the place of a name.
    private static bool IsAName(string name) =>
        name.Trim().Length > 0 && !PlaceholderIdentity.IsPlaceholder(name) && name is not ("local" or "deleted");

    // The account name, without the sign-in provider's id behind it and without a mail provider.
    private static string Handle(string identifier) => identifier.Split("__")[0].Split('@')[0];
}
