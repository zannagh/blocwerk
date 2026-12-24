// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the tests of a gym's sections share.</summary>
internal static class SectionKit
{
    public static GymSectionService SectionsAs(WallTestHarness h, User who, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymSectionService(h.DbContextFactory, current, NullLogger<GymSectionService>.Instance, kiosk);
    }

    /// <summary>
    /// A gym with a moderator, one section and one boulder in it, which the moderator set. From here on every save writes the feed's
    /// and the journal's rows along, as in the app: the guard of a section sees those too.
    /// </summary>
    public static async Task<SectionWorld> WorldAsync(WallTestHarness h)
    {
        h.DbContextFactory.Interceptors = [new ChangeJournalInterceptor(new Services.ChangeJournal()), StructureFeedKit.Interceptor()];
        var moderator = await GymKit.AccountAsync(h, "moderator");
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var section = await SectionsAs(h, moderator).AddAsync(gymId, "Cave");
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = section.Id, Name = "Red one", CreatedByUserId = moderator.Id };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return new SectionWorld(gymId, owner, moderator, section.Id, boulder.Id);
    }

    /// <summary>One more boulder in the section, which the moderator set.</summary>
    public static async Task<Guid> BoulderAsync(WallTestHarness h, SectionWorld w)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = w.SectionId, Name = "Blue one", CreatedByUserId = w.Moderator.Id };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    public static async Task<Wall> StoredAsync(WallTestHarness h, Guid sectionId)
    {
        await using var db = h.CreateContext();
        return await db.Walls.IgnoreQueryFilters().AsNoTracking().SingleAsync(w => w.Id == sectionId);
    }
}
