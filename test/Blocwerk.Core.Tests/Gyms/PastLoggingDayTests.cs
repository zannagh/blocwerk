// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// The gym as it was on the day of a past session open for logging: what the gym page, the map and the tick buttons read,
/// by the same rule the server takes a tick by.
/// </summary>
public sealed class PastLoggingDayTests
{
    [Fact]
    public async Task TheSessionsDay_ListsWhatHungThen_ArchivedSinceIncluded_NotWhatWasSetLater()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var later = await AddBoulderAsync(kit, "Set later", PastBoulderKit.Day.AddDays(1));
        var gone = await AddBoulderAsync(kit, "Gone since", PastBoulderKit.Day.AddDays(-3));
        await kit.ChangeAsync(gone, b => (b.IsArchived, b.ArchivedAt) = (true, PastBoulderKit.Start.AddDays(4)));
        var session = await OpenAsync(kit);

        var day = await SectionBoulderServiceTests.BouldersAs(kit.Harness, kit.Climber).OnSessionDayAsync(session.Id);

        Assert.NotNull(day);
        Assert.Equal(PastBoulderKit.Day, day.Day);
        var ids = day.Sections.SelectMany(s => s.Boulders).Select(b => b.Id).ToList();
        Assert.Contains(kit.World.BoulderId, ids);
        Assert.Contains(gone, ids);
        Assert.DoesNotContain(later, ids);
    }

    [Fact]
    public async Task SomebodyElsesSession_HasNoDay()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var session = await OpenAsync(kit);
        var other = await GymKit.AccountAsync(kit.Harness, "other");

        Assert.Null(await SectionBoulderServiceTests.BouldersAs(kit.Harness, other).OnSessionDayAsync(session.Id));
    }

    [Fact]
    public async Task TheButtonsCheck_FollowsTheServersRule()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var later = await AddBoulderAsync(kit, "Set later", PastBoulderKit.Day.AddDays(1));
        var gone = await AddBoulderAsync(kit, "Gone since", PastBoulderKit.Day.AddDays(-3));
        await kit.ChangeAsync(gone, b => (b.IsArchived, b.ArchivedAt) = (true, PastBoulderKit.Start.AddDays(4)));
        var session = await OpenAsync(kit);
        var attempts = PastLoggingKit.AttemptsAs(kit.Harness, PastLoggingKit.Current(kit.Climber));

        Assert.True(await attempts.FitsPastSessionAsync(kit.World.BoulderId, session.Id));
        Assert.True(await attempts.FitsPastSessionAsync(gone, session.Id));
        Assert.False(await attempts.FitsPastSessionAsync(later, session.Id));
        Assert.False(await attempts.FitsPastSessionAsync(kit.World.BoulderId, Guid.NewGuid()));
    }

    [Fact]
    public void TheDaysView_GreysASectionSetLater_WithItsReason_AndCountsWhatHungThen()
    {
        var (hung, later) = (Guid.NewGuid(), Guid.NewGuid());
        // In this year, which the text leaves out.
        var day = new DateOnly(DateTime.UtcNow.Year, 12, 24);
        var boulder = new GymDayBoulder(Guid.NewGuid(), "Blue", "6B", "blue", day.AddDays(-5), null, IsGone: true);
        var then = new GymDay(day, [new GymDaySection(hung, "Cave", [boulder])]);
        GymSectionCard[] now = [new(hung, "Cave", 4, day.AddDays(2), ["red"]), new(later, "Sawtooth", 9, day.AddDays(1), ["green"])];

        var view = PastGymView.Of(then, now, null);

        Assert.Equal((1, (DateOnly?)day.AddDays(-5)), (view.Sections[0].Boulders, view.Sections[0].LastSet));
        Assert.Equal(["blue"], view.Sections[0].Colors);
        Assert.Equal(0, view.Sections[1].Boulders);
        Assert.Equal("Set 25 Dec, after your day: not shown", view.Why[later]);
        Assert.False(view.Why.ContainsKey(hung));
        Assert.Equal([boulder.Id], view.OnMap.Select(b => b.Id));
        Assert.Contains(boulder.Id, view.Hung);
    }

    private static Task<ClimbingSession> OpenAsync(PastBoulderKit kit) =>
        kit.Sessions.OpenPastSessionAsync(kit.World.GymId, null, PastBoulderKit.Start, 90);

    private static async Task<Guid> AddBoulderAsync(PastBoulderKit kit, string name, DateOnly setOn)
    {
        await using var db = kit.Harness.CreateContext();
        var source = await db.Boulders.IgnoreQueryFilters().AsNoTracking().SingleAsync(b => b.Id == kit.World.BoulderId);
        var boulder = new Boulder { WallId = source.WallId, Name = name, CreatedByUserId = source.CreatedByUserId, SetOn = setOn };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }
}
