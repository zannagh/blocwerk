// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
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
        Assert.Equal(["5", "8"], shown.All);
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
        var levels = new ShownGrades(Hanging, SeesLevels);
        var grades = new ShownGrades([("5", null)], SeesLevels);

        Assert.Equal("level:5", levels.Kept("5"));
        Assert.Equal("5", GymMapFilter.Read(null, "level:5", null, [], levels).From);
        Assert.Null(GymMapFilter.Read(null, "5", null, [], levels).From);
        Assert.Equal("5", GymMapFilter.Read(null, grades.Kept("5"), null, [], grades).From);
        Assert.Null(GymMapFilter.Read(null, "level:5", null, [], grades).From);
    }

    [Theory]
    [InlineData("5", null, "Level 5 and up")]
    [InlineData(null, "6", "up to level 6")]
    [InlineData("5", "6", "Level 5 to 6")]
    [InlineData("5", "5", "Level 5")]
    public void Words_SayThatTheRangeIsOfLevels(string? from, string? to, string words) =>
        Assert.Equal(words, new GymMapFilter([], from, to).Words(levels: true));

    [Fact]
    public async Task TheSectionsList_OffersTheLevels_AndTheGradesOnceTheyAreOff()
    {
        using var h = new WallTestHarness();
        var w = await WorldAsync(h);

        await SectionAsync(h, w, async kit =>
        {
            var all = kit.HtmlNow();
            Assert.Contains("aria-label=\"Easiest level\"", all, StringComparison.Ordinal);
            Assert.Contains("<option value=\"5\"", all, StringComparison.Ordinal);
            Assert.DoesNotContain("<option value=\"6B\"", all, StringComparison.Ordinal);

            await kit.TapAsync<SectionFilter>(f => f.FromAsync("5"));
            await kit.TapAsync<SectionFilter>(f => f.ToAsync("5"));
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

        await MapAsync(h, w, async kit =>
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
            Assert.Contains("<option value=\"6\"", picker, StringComparison.Ordinal);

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

    private static List<bool> Found(ShownGrades shown, string? from, string? to) =>
        [.. Hanging.Select(b => shown.Within(b.Grade, b.Level, from, to))];

    // Two of level 5, one of them a 6C, and one of level 6, beside the section's own boulder.
    private static async Task<SectionWorld> WorldAsync(WallTestHarness h)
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

    private static Task SectionAsync(WallTestHarness h, SectionWorld w, Func<GymPageKit, Task> whileOpen) => GymPageKit.RenderAsync<SectionPage>(
        h, w.Moderator, $"gyms/{w.GymId}/sections/{w.SectionId}", new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId }, whileOpen: whileOpen);

    private static Task MapAsync(WallTestHarness h, SectionWorld w, Func<GymPageKit, Task> whileOpen)
    {
        var maps = Substitute.For<IGymMapService>();
        maps.PublishedAsync(default).ReturnsForAnyArgs(new GymMapDocument([GymMapKit.Floor(GymMapKit.Section(w.SectionId))]));
        return GymPageKit.RenderAsync<Blocwerk.Web.Components.Pages.Gyms.GymPage>(
            h, w.Moderator, $"gyms/{w.GymId}?from=level:5&to=level:5", new() { ["GymId"] = w.GymId }, maps: maps, whileOpen: whileOpen);
    }
}
