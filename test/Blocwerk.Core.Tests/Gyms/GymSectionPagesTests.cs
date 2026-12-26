// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using GymPage = Blocwerk.Web.Components.Pages.Gyms.GymPage;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The sections on a gym's page, and a section's own page with its filter and its archive.</summary>
public sealed class GymSectionPagesTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task TheGymsPage_ShowsItsOpenSections_WithWhatStandsThere()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await AddAsync(h, w, new SectionBoulderInput("6A", "red", SetOn: Today.AddDays(-2)), new SectionBoulderInput("7A", "blue", SetOn: Today.AddDays(-9)));
        var sections = SectionKit.SectionsAs(h, w.Owner);
        await sections.AddAsync(w.GymId, "Slab");
        await sections.SetArchivedAsync((await sections.AddAsync(w.GymId, "Old barn")).Id, true);
        await ArchiveAsync(h, w.BoulderId);
        var climber = await GymKit.AccountAsync(h, "climber");

        var cards = await SectionBoulderServiceTests.BouldersAs(h, climber).SectionsAsync(w.GymId);
        var html = (await RenderGymAsync(h, climber, w.GymId)).Html;

        Assert.Equal(["Cave", "Slab"], cards.Select(c => c.Name));
        Assert.Equal((2, Today.AddDays(-2)), (cards[0].Boulders, cards[0].LastSet!.Value));
        Assert.Equal(["red", "blue"], cards[0].Colors);
        Assert.Equal((0, null), (cards[1].Boulders, cards[1].LastSet));
        Assert.Contains($"href=\"/gyms/{w.GymId}/sections/{w.SectionId}\"", html, StringComparison.Ordinal);
        Assert.Contains("2 boulders", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Old barn", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABoulderWithoutADay_IsNoLatestSet_NeitherOnTheCardNorInTheList()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");

        // The one there was added today, without a day.
        var undated = (await SectionBoulderServiceTests.BouldersAs(h, climber).SectionsAsync(w.GymId)).Single();
        await AddAsync(h, w, new SectionBoulderInput("7A", "blue", "With a day", Today.AddDays(-5)));
        var card = (await SectionBoulderServiceTests.BouldersAs(h, climber).SectionsAsync(w.GymId)).Single();
        var gym = (await RenderGymAsync(h, climber, w.GymId)).Html;
        var list = (await RenderSectionAsync(h, climber, w.GymId, w.SectionId)).Html;

        Assert.Equal((1, null), (undated.Boulders, undated.LastSet));
        Assert.Equal((2, Today.AddDays(-5)), (card.Boulders, card.LastSet!.Value));
        Assert.Matches($"<span class=\"visually-hidden\"[^>]*>{string.Join(", ", card.Colors.Select(SectionColors.Name))}</span>", gym);
        Assert.InRange(list.IndexOf("With a day", StringComparison.Ordinal), 0, list.IndexOf("No date", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ABoulderTakenDown_IsCountedForWhoSeesItInTheList()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.TakenDown, BoulderTakeDown.ByGym));
        }

        foreach (var (who, count) in new[] { (w.Moderator, 1), (await GymKit.AccountAsync(h, "climber"), 0) })
        {
            var service = SectionBoulderServiceTests.BouldersAs(h, who);
            Assert.Equal(count, (await service.SectionsAsync(w.GymId)).Single().Boulders);
            Assert.Equal(count, (await service.ListAsync(w.SectionId))!.Boulders.Count);
        }
    }

    [Fact]
    public async Task WhoMayNotReadThem_GetsNoSections()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);

        Assert.Empty(await SectionBoulderServiceTests.BouldersAs(h, w.Owner, kiosk).SectionsAsync(w.GymId));
        Assert.Empty(await SectionBoulderServiceTests.BouldersAs(h, await GymKit.AccountAsync(h, "gone", suspended: true)).SectionsAsync(w.GymId));
        await GymKit.HideAsync(h, w.GymId);
        Assert.Empty(await SectionBoulderServiceTests.BouldersAs(h, await GymKit.AccountAsync(h, "climber")).SectionsAsync(w.GymId));
        Assert.Single(await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).SectionsAsync(w.GymId));
    }

    [Fact]
    public async Task LoggingByGrade_IsFoldedAwayOnlyWhereThereAreSections()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Without sections");
        var w = await SectionKit.WorldAsync(h);

        var plain = (await RenderGymAsync(h, owner, gymId)).Html;
        var withSections = (await RenderGymAsync(h, w.Owner, w.GymId)).Html;

        Assert.DoesNotContain("gym-sections", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("<details", plain, StringComparison.Ordinal);
        Assert.Matches("<details class=\"gym-log-more\"[^>]*>\\s*<summary[^>]*><h2 id=\"gym-log\"[^>]*>Not in a section\\? Log by grade", withSections);
        Assert.DoesNotMatch("<details[^>]* open", withSections);
    }

    [Fact]
    public async Task ASectionsPage_ListsTheLatestSetFirst_AndTheArchiveApart()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await ArchiveAsync(h, w.BoulderId);
        await AddAsync(h, w, new SectionBoulderInput("6A", "red", "Older one", Today.AddDays(-9)), new SectionBoulderInput("7A", "blue", "Newer one", Today.AddDays(-2), "No arete"));
        var climber = await GymKit.AccountAsync(h, "climber");

        var html = (await RenderSectionAsync(h, climber, w.GymId, w.SectionId)).Html;
        var archive = (await RenderSectionAsync(h, climber, w.GymId, w.SectionId, archive: true)).Html;

        Assert.InRange(html.IndexOf("Newer one", StringComparison.Ordinal), 0, html.IndexOf("Older one", StringComparison.Ordinal));
        Assert.Contains("No arete", html, StringComparison.Ordinal);
        Assert.Contains("Archive of Cave", archive, StringComparison.Ordinal);
        Assert.Contains("1 boulder<", archive, StringComparison.Ordinal);
        Assert.DoesNotContain("Newer one", archive, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASectionOfAnotherGym_OrOfAHiddenOne_IsNotFound()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (other, _) = await GymKit.GymAsync(h, "Another gym");
        var climber = await GymKit.AccountAsync(h, "climber");

        var wrongGym = (await RenderSectionAsync(h, climber, other, w.SectionId)).Html;
        await GymKit.HideAsync(h, w.GymId);
        var hidden = (await RenderSectionAsync(h, climber, w.GymId, w.SectionId)).Html;

        Assert.All([wrongGym, hidden], html =>
        {
            Assert.Contains("Section not found.", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Cave", html, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(true, "red", null, null, "a,d")]
    [InlineData(true, null, "6A", "6C", "a,b")]
    [InlineData(true, null, "6C", null, "b,c")]
    [InlineData(true, "red", null, "6C", "a")]
    [InlineData(false, null, "V5", "V5", "b")]
    public async Task TheFilter_NarrowsByColourAndByTheGradeAsShown(bool font, string? color, string? from, string? to, string left)
    {
        IReadOnlyList<SectionBoulderView> kept = [];
        using var h = new WallTestHarness();
        Action<(IReadOnlyList<SectionBoulderView> Boulders, SectionTag? Like)> keep = left => kept = left.Boulders;
        IReadOnlyList<SectionBoulderView> all = [View("a", "6A", "red"), View("b", "6C", "blue"), View("c", "7A", "blue"), View("d", null, "red")];
        var given = new Dictionary<string, object?>
        {
            [nameof(SectionFilter.Boulders)] = all,
            [nameof(SectionFilter.PreferFont)] = font,
            [nameof(SectionFilter.OnChanged)] = new EventCallback<(IReadOnlyList<SectionBoulderView> Boulders, SectionTag? Like)>(null, keep),
        };
        await GymPageKit.RenderAsync<SectionFilter>(h, await GymKit.AccountAsync(h, "climber"), "gyms", given, whileOpen: async open =>
        {
            var filter = open.The<SectionFilter>();
            await filter.FromAsync(from);
            await filter.ToAsync(to);
            if (color is not null)
            {
                await filter.PickAsync(color);
            }
        });

        Assert.Equal(left.Split(','), kept.Select(b => b.Name));
    }

    private static SectionBoulderView View(string name, string? grade, string color) => new(Guid.NewGuid(), name, grade, color, Today, null, false, false);

    private static Task<GymPageKit> RenderGymAsync(WallTestHarness h, User who, Guid gymId) =>
        GymPageKit.RenderAsync<GymPage>(h, who, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId });

    private static Task<GymPageKit> RenderSectionAsync(WallTestHarness h, User who, Guid gymId, Guid sectionId, bool archive = false) =>
        GymPageKit.RenderAsync<SectionPage>(h, who, $"gyms/{gymId}/sections/{sectionId}{(archive ? "?archive=true" : null)}", new()
        {
            [nameof(SectionPage.GymId)] = gymId,
            [nameof(SectionPage.SectionId)] = sectionId,
        });

    private static async Task AddAsync(WallTestHarness h, SectionWorld w, params SectionBoulderInput[] boulders)
    {
        foreach (var boulder in boulders)
        {
            await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).AddAsync(w.SectionId, boulder);
        }
    }

    private static async Task ArchiveAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == boulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsArchived, true));
    }
}
