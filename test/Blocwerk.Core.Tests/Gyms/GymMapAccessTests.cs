// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Who may read and change a gym's map.</summary>
public sealed class GymMapAccessTests
{
    [Fact]
    public async Task TheGymsPeople_DraftPublishAndRestore()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var admin = await GymKit.AccountAsync(h, "admin");
        await AddMemberAsync(h, w.GymId, admin, GymRole.Admin);

        foreach (var who in new[] { w.Owner, admin, w.Moderator })
        {
            var maps = GymMapKit.MapsAs(h, who);
            var saved = await maps.SaveDraftAsync(w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId, x: Array.IndexOf(new[] { w.Owner, admin, w.Moderator }, who) + 1)), (await maps.DraftAsync(w.GymId)).Revision);
            var published = await maps.PublishAsync(w.GymId, saved.Revision);
            Assert.True(published.Stored);
            var restored = await maps.RestoreAsync(w.GymId, published.Number!.Value, published.Revision);
            Assert.True(restored.Stored);
            Assert.True((await maps.DiscardDraftAsync(w.GymId, restored.Revision)).Stored);
            Assert.NotEmpty(await maps.VersionsAsync(w.GymId));
            Assert.NotNull(await maps.VersionAsync(w.GymId, published.Number.Value));
            Assert.NotNull(await maps.PublishedAsync(w.GymId));
        }
    }

    [Fact]
    public async Task AnybodyElse_ReadsThePublishedMapAtMost()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)));
        var climber = await GymKit.AccountAsync(h, "climber");
        var barred = await GymKit.AccountAsync(h, "barred");
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = barred.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        var rootAdmin = await GymKit.AccountAsync(h, "root", appAdmin: true);
        var stranger = (await GymKit.GymAsync(h, "Another gym")).Owner;
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);
        await AddMemberAsync(h, w.GymId, suspended, GymRole.Admin);

        foreach (var who in new[] { climber, barred, rootAdmin, stranger })
        {
            Assert.NotNull(await GymMapKit.MapsAs(h, who).PublishedAsync(w.GymId));
            await AssertRefusedAsync(GymMapKit.MapsAs(h, who), w.GymId);
        }

        Assert.Null(await GymMapKit.MapsAs(h, suspended).PublishedAsync(w.GymId));
        await AssertRefusedAsync(GymMapKit.MapsAs(h, suspended), w.GymId);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymMapKit.MapsAs(h, null).PublishedAsync(w.GymId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymMapKit.MapsAs(h, null).DraftAsync(w.GymId));

        await GymKit.HideAsync(h, w.GymId);
        Assert.Null(await GymMapKit.MapsAs(h, climber).PublishedAsync(w.GymId));
        Assert.NotNull(await GymMapKit.MapsAs(h, w.Moderator).PublishedAsync(w.GymId));
    }

    [Fact]
    public async Task AKioskTablet_IsRefused_AndSoIsAChangeWithoutTheRules()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var maps = GymMapKit.MapsAs(h, w.Owner, kiosk);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => maps.PublishedAsync(w.GymId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => maps.DraftAsync(w.GymId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => maps.SaveDraftAsync(w.GymId, GymMapKit.Map(), 0));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => maps.DiscardDraftAsync(w.GymId, 0));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => maps.PublishAsync(w.GymId, 0));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => maps.VersionsAsync(w.GymId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => maps.VersionAsync(w.GymId, 1));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => maps.RestoreAsync(w.GymId, 1, 0));

        w.Owner.TermsAcceptedAt = null;
        await Assert.ThrowsAsync<TermsNotAcceptedException>(() => GymMapKit.MapsAs(h, w.Owner).SaveDraftAsync(w.GymId, GymMapKit.Map(), 0));
        await using var db = h.CreateContext();
        Assert.False(await db.GymPlans.AnyAsync());
    }

    private static async Task AddMemberAsync(WallTestHarness h, Guid gymId, User who, GymRole role)
    {
        await using var db = h.CreateContext();
        db.GymMembers.Add(new GymMember { GymId = gymId, UserId = who.Id, Role = role });
        await db.SaveChangesAsync();
    }

    private static async Task AssertRefusedAsync(GymMapService maps, Guid gymId)
    {
        Func<Task>[] calls =
        [
            () => maps.DraftAsync(gymId),
            () => maps.SaveDraftAsync(gymId, GymMapKit.Map(), 0),
            () => maps.DiscardDraftAsync(gymId, 0),
            () => maps.PublishAsync(gymId, 0),
            () => maps.VersionsAsync(gymId),
            () => maps.VersionAsync(gymId, 1),
            () => maps.RestoreAsync(gymId, 1, 0),
        ];
        foreach (var call in calls)
        {
            var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(call);
            Assert.Equal(GymMapService.NotAllowed, refused.Message);
        }
    }
}
