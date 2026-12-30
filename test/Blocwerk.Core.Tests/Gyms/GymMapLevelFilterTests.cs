// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A level picked on a gym's map: how the address and the memory hold it, and what becomes of it when the levels change.</summary>
public sealed class GymMapLevelFilterTests
{
    private const string Gone = "no boulder here has the level you picked";

    [Fact]
    public async Task APickedLevel_IsKeptByItsId_InTheAddressAndTheMemory()
    {
        using var h = new WallTestHarness();
        var w = await SectionLevelFilterTests.WorldAsync(h);
        var five = await PickOfAsync(h, w, "5");
        var browser = new PageBrowser();
        var preferences = GymPreferenceTests.As(h, w.Moderator);

        await SectionLevelFilterTests.MapAsync(h, w, null, js: browser, preferences: preferences, whileOpen: async kit =>
        {
            await NarrowAsync(kit, new GymMapFilter([], five));

            Assert.Contains(await AddressAsync(kit, browser), call => call.EndsWith($"\"from\", \"{five}\")", StringComparison.Ordinal));
        });

        var kept = await preferences.FilterAsync(w.GymId);
        Assert.Equal((five, (string?)null), (kept!.From, kept.To));
    }

    [Fact]
    public async Task ARenamedLevel_StaysPicked_UnderItsNewName()
    {
        using var h = new WallTestHarness();
        var w = await SectionLevelFilterTests.WorldAsync(h);
        var five = await PickOfAsync(h, w, "5");

        await SectionLevelFilterTests.MapAsync(h, w, $"?from={five}&to={five}", async kit =>
        {
            var table = GradeLevelKit.LevelsAs(h, w.Moderator);
            var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
            rows[4] = rows[4] with { Name = "Pink" };
            await table.SaveNowAsync(w.GymId, rows);
            await ReadAgainAsync(kit);

            var html = WebUtility.HtmlDecode(kit.HtmlNow());
            Assert.Matches("<h2[^>]*>2 boulders here match</h2>", html);
            Assert.Contains("Level Pink", html, StringComparison.Ordinal);
            Assert.DoesNotContain(Gone, html, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task ALevelThatNoBoulderHasAnyMore_IsLetGoWhileTheMapIsOpen_AndThePageSaysSo()
    {
        using var h = new WallTestHarness();
        var w = await SectionLevelFilterTests.WorldAsync(h);
        var (five, six) = (await PickOfAsync(h, w, "5"), await PickOfAsync(h, w, "6"));

        await SectionLevelFilterTests.MapAsync(h, w, $"?from={five}&to={six}", async kit =>
        {
            await using (var db = h.CreateContext())
            {
                await db.Boulders.IgnoreQueryFilters().Where(b => b.Name == "Only six").ExecuteUpdateAsync(s => s.SetProperty(b => b.IsArchived, true));
            }

            await ReadAgainAsync(kit);

            var html = WebUtility.HtmlDecode(kit.HtmlNow());
            Assert.Contains("Level 5 and up", html, StringComparison.Ordinal);
            Assert.Contains(Gone, html, StringComparison.Ordinal);

            await NarrowAsync(kit, GymMapFilter.None);
            Assert.DoesNotContain(Gone, kit.HtmlNow(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task OpeningTheMap_ChangesNothingOfWhatWasKept_UntilTheNoteAboutTheLevelIsRead()
    {
        using var h = new WallTestHarness();
        var w = await SectionLevelFilterTests.WorldAsync(h);
        var preferences = GymPreferenceTests.As(h, w.Moderator);
        var gone = $"{GymFilterMemory.LevelMark}{Guid.NewGuid()}";
        await preferences.SaveFilterAsync(w.GymId, new GymFilterMemory(["red", "green"], gone, null, null));

        await SectionLevelFilterTests.MapAsync(h, w, null, preferences: preferences, whileOpen: async kit =>
        {
            Assert.Contains(Gone, kit.HtmlNow(), StringComparison.Ordinal);
            var opened = await preferences.FilterAsync(w.GymId);
            Assert.Equal(["red", "green"], opened!.Colors);
            Assert.Equal(gone, opened.From);

            await kit.TapAsync<GymMapPart>(part => part.ForgetLevelAsync());
            Assert.DoesNotContain(Gone, kit.HtmlNow(), StringComparison.Ordinal);
        });

        // No green one hangs today; it is kept all the same.
        var kept = await preferences.FilterAsync(w.GymId);
        Assert.Equal(["red", "green"], kept!.Colors);
        Assert.Null(kept.From);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhereNoLevelsAreShown_TheNoteSaysThat_AndNotThatNoBoulderHasTheLevel(bool switchedOff)
    {
        using var h = new WallTestHarness();
        var w = await SectionLevelFilterTests.WorldAsync(h);
        var preferences = GymPreferenceTests.As(h, w.Moderator);
        var five = await PickOfAsync(h, w, "5");
        await preferences.SaveFilterAsync(w.GymId, new GymFilterMemory([], five, null, null));
        if (switchedOff)
        {
            await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);
        }
        else
        {
            w.Moderator.PrefersUsualScaleInGyms = true;
        }

        await SectionLevelFilterTests.MapAsync(h, w, null, preferences: preferences, whileOpen: kit =>
        {
            Assert.Contains("show plain grades now", kit.HtmlNow(), StringComparison.Ordinal);
            Assert.DoesNotContain(Gone, kit.HtmlNow(), StringComparison.Ordinal);
            return Task.CompletedTask;
        });

        Assert.Equal(five, (await preferences.FilterAsync(w.GymId))!.From);
    }

    [Fact]
    public async Task WhenTheBouldersCannotBeReadAgain_ThePickedLevelStaysInTheAddress()
    {
        using var h = new WallTestHarness();
        var w = await SectionLevelFilterTests.WorldAsync(h);
        var five = await PickOfAsync(h, w, "5");
        var browser = new PageBrowser();
        var fails = false;
        var real = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var boulders = Substitute.For<ISectionBoulderService>();
        boulders.SectionsAsync(default).ReturnsForAnyArgs(_ => real.SectionsAsync(w.GymId));
        boulders.OnMapAsync(default).ReturnsForAnyArgs(_ => fails ? throw new InvalidOperationException("down") : real.OnMapAsync(w.GymId));

        await SectionLevelFilterTests.MapAsync(h, w, $"?from={five}", js: browser, boulders: boulders, whileOpen: async kit =>
        {
            fails = true;
            await ReadAgainAsync(kit);

            Assert.Contains("Level 5 and up", WebUtility.HtmlDecode(kit.HtmlNow()), StringComparison.Ordinal);
            Assert.Contains(await AddressAsync(kit, browser), call => call.EndsWith($"\"from\", \"{five}\")", StringComparison.Ordinal));

            fails = false;
            await ReadAgainAsync(kit);
            Assert.Matches("<h2[^>]*>4 boulders here match</h2>", kit.HtmlNow());
        });
    }

    private static async Task<string> PickOfAsync(WallTestHarness h, SectionWorld w, string name) =>
        GymFilterMemory.LevelMark + (await GradeLevelKit.LevelsAs(h, w.Moderator).GetAsync(w.GymId)).Levels.Single(l => l.Name == name).Id;

    // A climb logged there reads the boulders again.
    private static Task ReadAgainAsync(GymPageKit kit) => kit.TapAsync<GymMapPart>(part => part.OnLogged.InvokeAsync());

    private static Task NarrowAsync(GymPageKit kit, GymMapFilter to) => kit.TapAsync<GymMapPart>(part =>
    {
        part.Narrow(to);
        return Task.CompletedTask;
    });

    // The test's page is never "after render", where the address is written.
    private static async Task<List<string>> AddressAsync(GymPageKit kit, PageBrowser browser)
    {
        browser.TakeCalls();
        await kit.TapAsync<GymMapPart>(part => part.WriteAddressAsync());
        return browser.TakeCalls();
    }
}
