// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym's boulders are filtered by its own levels, and by grade for whoever does not see them.</summary>
public sealed class SectionLevelFilterTests
{
    private static readonly GradeReader SeesLevels = new(Font: true);
    private static readonly GradeReader SeesGrades = new(Font: true, SeesLevels: false);

    // A rough 5, a 5 the gym says is a 6C, a rough 8 with the open top, and one without anything.
    private static readonly (string? Grade, BoulderLevel? Level)[] Hanging =
    [
        ("7B", Level("8", "7B", null, false)), ("6B", Level("5", "6A+", "6B+", false)), ("6C", Level("5", "6A+", "6B+", true)), (null, null),
    ];

    [Fact]
    public void WhoSeesLevels_IsOfferedThoseThatHang_AndFindsABoulderByItsLevelWhateverItsGrade()
    {
        var shown = new ShownGrades(Hanging, SeesLevels);

        Assert.True(shown.ByLevel);
        Assert.Equal(["5", "8"], Names(shown));
        Assert.Equal([false, true, true, false], Found(shown, "5", "5"));
        Assert.Equal([true, false, false, false], Found(shown, "8", null));
        Assert.Equal([true, true, true, true], Found(shown, null, null));
    }

    [Theory]
    [InlineData("6A+", "6A+", "rough 5")]
    [InlineData("6B", "6B", "rough 5")]
    [InlineData("6B+", null, "rough 8,rough 5,exact 6C")]
    [InlineData("6C", "6C", "exact 6C")]
    [InlineData("7B", null, "rough 8")]
    public void WhoSeesGrades_FindsARoughBoulderByEveryGradeOfItsRange(string? from, string? to, string found)
    {
        var shown = new ShownGrades(Hanging, SeesGrades);
        string[] names = ["rough 8", "rough 5", "exact 6C", "none"];

        Assert.False(shown.ByLevel);
        Assert.Equal(["6A+", "6B", "6B+", "6C", "7B"], shown.All);
        Assert.Equal(found.Split(','), names.Zip(Found(shown, from, to)).Where(n => n.Second).Select(n => n.First));
    }

    [Fact]
    public void AnOpenTop_IsFoundByEveryHarderGradeThatHangs_ButOffersOnlyItsLowest()
    {
        var top = Level("8", "7B", null, false);
        var shown = new ShownGrades([("7B", top), ("7C", null)], SeesGrades);

        Assert.Equal(["7B", "7C"], shown.All);
        Assert.True(shown.Within("7B", top, "7C", "7C"));
    }

    [Fact]
    public void OnTheVScale_ARangeIsFoundByWhatItsGradesReadAs()
    {
        var shown = new ShownGrades(Hanging, SeesGrades with { Font = false });

        Assert.Equal(["V3", "V4-", "V4+", "V5", "V8"], shown.All);
        Assert.Equal([false, true, false, false], Found(shown, "V3", "V3"));
    }

    [Fact]
    public void AKeptLevel_IsNeverReadAsTheFontGradeOfTheSameName_NorTheOtherWayRound()
    {
        var levels = new ShownGrades([Hanging[1]], SeesLevels);
        var grades = new ShownGrades([("5", null)], SeesLevels);
        var kept = $"level:{Hanging[1].Level!.Id}";

        Assert.Equal([kept], levels.All);
        Assert.Equal(kept, GymMapFilter.Read(null, kept, null, [], levels).From);
        Assert.Null(GymMapFilter.Read(null, "5", null, [], levels).From);
        Assert.Null(GymMapFilter.Read(null, "level:5", null, [], levels).From);
        Assert.Equal("5", GymMapFilter.Read(null, "5", null, [], grades).From);
        Assert.Null(GymMapFilter.Read(null, kept, null, [], grades).From);
    }

    [Fact]
    public void ARetiredLevel_IsOnePickWithTheOfferedOneOfItsName_WhichPlacesIt()
    {
        var retired = Level("5", "4", "4+", false) with { IsRetired = true };
        var (four, five, six) = (Level("4", "5+", "6A+", false), Level("5", "6A+", "6B+", false), Level("6", "6B+", "6C+", false));
        (string?, BoulderLevel?)[] hanging = [("4", retired), ("6C", six), ("6B", five), ("6A", four)];

        var shown = new ShownGrades(hanging, SeesLevels);

        Assert.Equal(["4", "5", "6"], Names(shown));
        Assert.Equal($"level:{five.Id}", shown.Find($"level:{retired.Id}"));
        Assert.True(shown.Within("4", retired, Pick(shown, "5"), Pick(shown, "5")));
        Assert.False(shown.Within("4", retired, null, Pick(shown, "4")));
    }

    [Fact]
    public void LevelsThatStartAtTheSameGrade_AreOrderedByTheirRange_WhateverHangsFirst()
    {
        var (retired, five) = (Level("Old", "6A+", "6A+", false) with { IsRetired = true }, Level("5", "6A+", "6B+", false));

        Assert.Equal(["Old", "5"], Names(new ShownGrades([("6A+", retired), ("6B", five)], SeesLevels)));
        Assert.Equal(["Old", "5"], Names(new ShownGrades([("6B", five), ("6A+", retired)], SeesLevels)));
    }

    [Fact]
    public async Task AnArchivedRoughBoulder_IsFoundByTheGradeItIsShownWith_OnceItsLevelMovedOn()
    {
        using var h = new WallTestHarness();
        var w = await WorldAsync(h);
        var boulders = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var rough = (await boulders.ListAsync(w.SectionId))!.Boulders.Single(b => b.Name == "Rough five");
        await boulders.ArchiveAsync(rough.Id);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == rough.Id).ExecuteUpdateAsync(s => s.SetProperty(b => b.SetOn, (DateOnly?)null));
        }

        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[4] = rows[4] with { From = "6A+", To = "6A+", CountsAs = "6A+" };
        await table.SaveNowAsync(w.GymId, rows);

        var archive = (await boulders.ListAsync(w.SectionId, archived: true))!.Boulders.Select(b => (b.Id, b.Grade, b.Level)).ToList();
        var day = await boulders.OnDayAsync(w.GymId, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1));
        var past = PastGymView.Of(day, [], null).OnMap.Select(b => (b.Id, b.Grade, b.Level)).ToList();

        Assert.All([archive, past], list =>
        {
            var (_, grade, level) = list.Single(b => b.Id == rough.Id);
            var grades = new ShownGrades(list.Select(b => (b.Grade, b.Level)), SeesGrades);
            var levels = new ShownGrades(list.Select(b => (b.Grade, b.Level)), SeesLevels);
            Assert.Equal("~6B", SeesGrades.Of(grade, level));
            Assert.Contains("6B", grades.All);
            Assert.DoesNotContain("6A+", grades.All);
            Assert.True(grades.Within(grade, level, "6B", "6B"));
            Assert.True(levels.Within(grade, level, Pick(levels, "5"), Pick(levels, "5")));
        });
    }

    [Theory]
    [InlineData("5", null, "Level 5 and up")]
    [InlineData(null, "6", "up to level 6")]
    [InlineData("5", "6", "Level 5 to 6")]
    [InlineData("5", "5", "Level 5")]
    public void Words_SayThatTheRangeIsOfLevels(string? from, string? to, string words)
    {
        var shown = new ShownGrades([("6B", Level("5", "6A+", "6B+", false)), ("6C", Level("6", "6B+", "6C+", false))], SeesLevels);

        Assert.Equal(words, new GymMapFilter([], Pick(shown, from), Pick(shown, to)).Words(shown));
    }

    [Fact]
    public async Task TheSectionsList_OffersTheLevels_AndTheGradesOnceTheyAreOff()
    {
        using var h = new WallTestHarness();
        var w = await WorldAsync(h);
        var five = await LevelIdAsync(h, w, "5");

        await SectionAsync(h, w, async kit =>
        {
            var all = kit.HtmlNow();
            Assert.Contains("aria-label=\"Easiest level\"", all, StringComparison.Ordinal);
            Assert.Matches($"<option value=\"level:{five}\"[^>]*>5</option>", all);
            Assert.DoesNotContain("<option value=\"6B\"", all, StringComparison.Ordinal);

            await kit.TapAsync<SectionFilter>(f => f.FromAsync($"level:{five}"));
            await kit.TapAsync<SectionFilter>(f => f.ToAsync($"level:{five}"));
            var fives = kit.HtmlNow();
            Assert.Contains("Rough five", fives, StringComparison.Ordinal);
            Assert.Contains("Hard five", fives, StringComparison.Ordinal);
            Assert.DoesNotContain("Only six", fives, StringComparison.Ordinal);
        });
        await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);

        await SectionAsync(h, w, kit =>
        {
            var off = kit.HtmlNow();
            Assert.Contains("aria-label=\"Easiest grade\"", off, StringComparison.Ordinal);
            Assert.Contains("<option value=\"6B\"", off, StringComparison.Ordinal);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task TheMap_IsFilteredByLevelFromTheAddress_AndLetsTheLevelGoOnceTheyAreOff()
    {
        using var h = new WallTestHarness();
        var w = await WorldAsync(h);
        var (five, six) = (await LevelIdAsync(h, w, "5"), await LevelIdAsync(h, w, "6"));

        await MapAsync(h, w, $"?from=level:{five}&to=level:{five}", async kit =>
        {
            var html = WebUtility.HtmlDecode(kit.HtmlNow());
            Assert.Matches("<h2[^>]*>2 boulders here match</h2>", html);
            Assert.Contains("Level 5", html, StringComparison.Ordinal);

            await kit.TapAsync<GymMapPart>(part =>
            {
                part.ToggleFiltering();
                return Task.CompletedTask;
            });
            var picker = kit.HtmlNow();
            Assert.Contains("Easiest level", picker, StringComparison.Ordinal);
            Assert.Matches($"<option value=\"level:{six}\"[^>]*>6</option>", picker);

            // Switched off while the map is open: a climb logged there reads the boulders again.
            await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);
            await kit.TapAsync<GymMapPart>(part => part.OnLogged.InvokeAsync());
            var off = kit.HtmlNow();
            Assert.DoesNotContain("Easiest level", off, StringComparison.Ordinal);
            Assert.Contains("<option value=\"6B\"", off, StringComparison.Ordinal);
            Assert.DoesNotContain(" match</span>", off, StringComparison.Ordinal);
        });
    }

    private static BoulderLevel Level(string name, string from, string? to, bool isExact) => new(Guid.NewGuid(), name, from, to, isExact);

    private static IEnumerable<string> Names(ShownGrades shown) => shown.All.Select(shown.Name);

    private static string? Pick(ShownGrades shown, string? name) => name is null ? null : shown.All.Single(p => shown.Name(p) == name);

    private static List<bool> Found(ShownGrades shown, string? from, string? to) =>
        [.. Hanging.Select(b => shown.Within(b.Grade, b.Level, Pick(shown, from), Pick(shown, to)))];

    // Two of level 5, one of them a 6C, and one of level 6, beside the section's own boulder.
    internal static async Task<SectionWorld> WorldAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "7C");
        var levels = await GradeLevelKit.EightOnAsync(h, w.GymId, w.Moderator);
        var boulders = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        await boulders.AddAsync(w.SectionId, new SectionBoulderInput(null, "red", "Rough five", LevelId: levels["5"]));
        await boulders.AddAsync(w.SectionId, new SectionBoulderInput("6C", "blue", "Hard five", LevelId: levels["5"]));
        await boulders.AddAsync(w.SectionId, new SectionBoulderInput(null, "red", "Only six", LevelId: levels["6"]));
        return w;
    }

    private static async Task<Guid> LevelIdAsync(WallTestHarness h, SectionWorld w, string name) =>
        (await GradeLevelKit.LevelsAs(h, w.Moderator).GetAsync(w.GymId)).Levels.Single(l => l.Name == name).Id;

    private static Task SectionAsync(WallTestHarness h, SectionWorld w, Func<GymPageKit, Task> whileOpen) => GymPageKit.RenderAsync<SectionPage>(
        h, w.Moderator, $"gyms/{w.GymId}/sections/{w.SectionId}", new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId }, whileOpen: whileOpen);

    internal static Task MapAsync(
        WallTestHarness h, SectionWorld w, string? query, Func<GymPageKit, Task> whileOpen,
        IJSRuntime? js = null, IGymPreferenceService? preferences = null, ISectionBoulderService? boulders = null)
    {
        var maps = Substitute.For<IGymMapService>();
        maps.PublishedAsync(default).ReturnsForAnyArgs(new GymMapDocument([GymMapKit.Floor(GymMapKit.Section(w.SectionId))]));
        return GymPageKit.RenderAsync<Blocwerk.Web.Components.Pages.Gyms.GymPage>(
            h, w.Moderator, $"gyms/{w.GymId}{query}", new() { ["GymId"] = w.GymId }, maps: maps, whileOpen: whileOpen, js: js, preferences: preferences, boulders: boulders);
    }
}
