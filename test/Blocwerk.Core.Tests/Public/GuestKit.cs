// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Visits of a public wall for the guest content tests.</summary>
internal static class GuestKit
{
    public static PublicGuestReader Reader(VisitorContentWorld w, ICurrentUserService? user = null, GuestVisit? visit = null) => new(
        new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.On),
        w.Harness.RootContextFactory,
        user ?? VisitorContentWorld.Nobody(),
        Substitute.For<IKioskContext>())
    {
        Visit = visit ?? new GuestVisit(),
    };

    /// <summary>From when on comments of people who do not share are shown; the migration writes it in the app.</summary>
    public static async Task ShowCommentsFromAsync(VisitorContentWorld w, DateTimeOffset from, bool told = true)
    {
        await using var db = w.Harness.CreateContext();
        db.Add(new GuestContentStart { CommentsFrom = from });
        await db.SaveChangesAsync();
        if (told)
        {
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.PublicWallNoticeFirstSeenAt, from.AddYears(-1)));
        }
    }

    /// <summary>When the person first closed the notice that visitors can read their comments; null for never.</summary>
    public static async Task ToldAsync(VisitorContentWorld w, User user, DateTimeOffset? at)
    {
        await using var db = w.Harness.CreateContext();
        await db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PublicWallNoticeFirstSeenAt, at).SetProperty(u => u.PublicWallNoticeSeenAt, at));
    }

    public static async Task<GuestCast> CastAsync(VisitorContentWorld w, Guid? viewer = null, GuestVisit? visit = null)
    {
        await using var db = w.Harness.RootContextFactory.CreateDbContext();
        return (visit ?? new GuestVisit()).Meet(await GuestPeopleQueries.LoadAsync(db, w.Harness.WallId, viewer, default));
    }

    public static async Task<PublicGuestPeople> PeopleAsync(VisitorContentWorld w, Guid? viewer = null)
    {
        var cast = await CastAsync(w, viewer);
        await using var db = w.Harness.RootContextFactory.CreateDbContext();
        return await PublicGuestPeople.LoadAsync(db, w.Harness.WallId, cast, new GuestShownRows());
    }

    public static async Task<PublicGuestBoulder> BoulderAsync(VisitorContentWorld w, Guid? viewer = null, Guid? boulder = null)
    {
        var cast = await CastAsync(w, viewer);
        await using var db = w.Harness.RootContextFactory.CreateDbContext();
        return await PublicGuestBoulder.LoadAsync(db, w.Harness.WallId, boulder ?? w.BoulderId, cast, new GuestShownRows());
    }

    /// <summary>A climb with its activity entry, climbed and logged at the given moments.</summary>
    public static async Task<Guid> ClimbAsync(VisitorContentWorld w, User by, DateTimeOffset climbed, DateTimeOffset logged)
    {
        await using var db = w.Harness.CreateContext();
        var attempt = new Attempt { BoulderId = w.BoulderId, UserId = by.Id, Type = Enums.AttemptType.Flash, Timestamp = climbed, Notes = "private-note" };
        db.AddRange(attempt, new ActivityLogEntry
        {
            WallId = w.Harness.WallId, BoulderId = w.BoulderId, UserId = by.Id, AttemptId = attempt.Id, Type = Enums.ActivityType.AttemptLogged,
            Timestamp = logged, Details = "private-details",
        });
        await db.SaveChangesAsync();
        return attempt.Id;
    }
}
