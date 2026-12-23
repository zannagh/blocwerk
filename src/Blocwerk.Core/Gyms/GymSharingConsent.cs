// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// The one reader of <see cref="User.SharesInfoInGyms"/>: whether somebody is named in a gym's sections. A yes to public walls does
/// not count here, and a hidden, suspended or erased account is never named, whatever the switch says.
/// </summary>
public static class GymSharingConsent
{
    /// <summary>Whether who does not share may stand under a made-up name in a section, as <see cref="PublicSharingConsent.MayBeUnnamed"/>.</summary>
    internal static readonly Expression<Func<User, bool>> MayBeUnnamed = u => !u.HiddenInGyms && !u.SharedInfoInGymsBefore;

    /// <summary>The users among <paramref name="users"/> who may be named in a gym's sections, as a query.</summary>
    /// <param name="db">The context the users are read on; its hidden list applies.</param>
    /// <param name="users">The users to narrow.</param>
    /// <returns>Those who agreed and may be shown at all.</returns>
    public static IQueryable<User> Sharing(BlocwerkDbContext db, IQueryable<User> users) =>
        PublicSharingConsent.Showable(db, users).Where(u => u.SharesInfoInGyms && !u.HiddenInGyms);

    /// <summary>Whether the person may be named in a gym's sections right now.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when they agreed and nothing stronger hides them.</returns>
    public static Task<bool> SharesAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default) =>
        Sharing(db, db.Users.AsNoTracking().Where(u => u.Id == userId)).AnyAsync(ct);

    /// <summary>How others see what the person writes in a gym's sections.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The same answer as others get with their comments (<see cref="GuestPeopleQueries.LoadOneAsync"/>).</returns>
    public static async Task<SectionNaming> NamingAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default) =>
        (await GuestPeopleQueries.LoadOneAsync(db, userId, Guid.Empty, ct))?.Showing switch
        {
            GuestShowing.AsThemselves => SectionNaming.Named,
            GuestShowing.MadeUp => SectionNaming.MadeUp,
            _ => SectionNaming.LeftOut,
        };
}
