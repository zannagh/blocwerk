// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The one reader of <see cref="User.SharesInfoOnPublicWalls"/>: whether a visitor of a public wall may be shown a person
/// as themselves. The account's switch is necessary and not enough: an account on the hidden list, a suspended account,
/// an erased account and the Ghost are never shared, whatever the switch says. It always asks the database, never a
/// <see cref="User"/> object someone holds (a circuit's cached user may be minutes old), and it takes the hidden list
/// from the context itself (<see cref="BlocwerkDbContext.HiddenAccountIds"/>): the whole list, whoever the viewer is and
/// whatever the context shows its own viewer, so a caller cannot get that part wrong.
/// </summary>
public static class PublicSharingConsent
{
    /// <summary>
    /// Whether who does not share may stand under a made-up name. Not who picked "nothing", and not who shared before: visitors
    /// knew the same rows by the real name. They are left out altogether.
    /// </summary>
    internal static readonly Expression<Func<User, bool>> MayBeUnnamed = u => !u.HiddenOnPublicWalls && !u.SharedInfoBefore;

    /// <summary>The users among <paramref name="users"/> who may be shown to visitors of a public wall, as a query.</summary>
    /// <param name="db">The context the users are read on; its hidden list applies.</param>
    /// <param name="users">The users to narrow.</param>
    /// <returns>Those who agreed and are not hidden, suspended, erased or the Ghost.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="db"/> is a public-only context.</exception>
    public static IQueryable<User> Sharing(BlocwerkDbContext db, IQueryable<User> users) =>
        Showable(db, users).Where(u => u.SharesInfoOnPublicWalls && !u.HiddenOnPublicWalls);

    /// <summary>Without whoever is never shown, whatever they agreed to: hidden, suspended and erased accounts and the Ghost.</summary>
    /// <param name="db">The context the users are read on; its hidden list applies.</param>
    /// <param name="users">The users to narrow.</param>
    /// <returns>Those a consent can show.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="db"/> is a public-only context.</exception>
    internal static IQueryable<User> Showable(BlocwerkDbContext db, IQueryable<User> users)
    {
        if (db.PublicOnly)
        {
            // Users are closed on a public-only context, so the answer there would be "nobody", silently.
            throw new InvalidOperationException(
                "Consent is read on an ordinary context (RootDbContextFactory), not on a public-only one: it has no people.");
        }

        var hidden = db.HiddenAccountIds;
        var ghost = GhostUser.Id;
        return users.Where(u => u.DeletedAt == null && u.SuspendedAt == null
            && u.Id != ghost && !hidden.Contains(u.Id));
    }

    /// <summary>The people among <paramref name="userIds"/> who may be shown to visitors right now.</summary>
    /// <param name="db">An ordinary context; a public-only one has no people and is refused.</param>
    /// <param name="userIds">The people to ask about.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The ids of those who share their info.</returns>
    public static async Task<IReadOnlySet<Guid>> SharingAsync(
        BlocwerkDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken ct = default)
    {
        var ids = userIds.ToArray();
        return (await Sharing(db, db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)))
            .Select(u => u.Id)
            .ToListAsync(ct)).ToHashSet();
    }

    /// <summary>Whether the person <paramref name="userId"/> may be shown to visitors right now.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when they share their info and nothing stronger hides them.</returns>
    public static async Task<bool> SharesAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default) =>
        (await SharingAsync(db, [userId], ct)).Contains(userId);
}
