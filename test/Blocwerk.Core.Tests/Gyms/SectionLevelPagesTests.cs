// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Where a boulder's grade stands on the pages of a gym, its level stands there while the gym's own grades are on.</summary>
public sealed class SectionLevelPagesTests
{
    private const string Side = "class=\"grade-side\"";

    [Fact]
    public async Task ThePagesShowTheLevel_AndTheBouldersPageItsRangeAndHard_UntilTheGradesAreOff()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6A");
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var levels = await GradeLevelKit.EightOnAsync(h, w.GymId, w.Moderator);
        var hard = await service.AddAsync(w.SectionId, At(2) with { LevelId = levels["5"], Grade = "6C" });
        var rough = await service.AddAsync(w.SectionId, At(3) with { LevelId = levels["6"] });

        var section = await SectionAsync(h, w);
        var ofHard = await BoulderAsync(h, w, hard.Id);
        var ofRough = await BoulderAsync(h, w, rough.Id);
        await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);
        var off = await SectionAsync(h, w);
        var ofHardOff = await BoulderAsync(h, w, hard.Id);

        Assert.Equal(["4", "5", "6"], Grades(section.Html).Order());
        Assert.Equal(["5", "6"], section.The<SectionCanvas>().Dots.Select(d => d.Grade).Order());
        Assert.Equal(["5"], Grades(ofHard.Html));
        Assert.Contains("Level 5: 6A&#x2B; to 6B&#x2B;", ofHard.Html, StringComparison.Ordinal);
        Assert.Matches(Side + "[^>]*>hard<", ofHard.Html);
        Assert.Contains("6B&#x2B; <span", ofHard.Html, StringComparison.Ordinal);
        Assert.Contains("Level 6: 6B&#x2B; to 6C&#x2B;", ofRough.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(Side, ofRough.Html, StringComparison.Ordinal);
        Assert.Equal(["6A", "6C", "6C"], Grades(off.Html).Order());
        Assert.Equal(["6C"], Grades(ofHardOff.Html));
        Assert.All([off.Html, ofHardOff.Html], html =>
        {
            Assert.DoesNotContain("Level", html, StringComparison.Ordinal);
            Assert.DoesNotContain(Side, html, StringComparison.Ordinal);
            Assert.DoesNotContain("~6", html, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task WhoPrefersTheirUsualScale_ReadsPlainGrades_WithTheRangeBesideARoughOne()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6A");
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var levels = await GradeLevelKit.EightOnAsync(h, w.GymId, w.Moderator);
        var hard = await service.AddAsync(w.SectionId, At(2) with { LevelId = levels["5"], Grade = "6C" });
        var rough = await service.AddAsync(w.SectionId, At(3) with { LevelId = levels["5"] });
        var open = await service.AddAsync(w.SectionId, At(2.5) with { LevelId = levels["8"] });
        w.Moderator.PrefersUsualScaleInGyms = true;

        var section = await SectionAsync(h, w);
        var ofHard = await BoulderAsync(h, w, hard.Id);
        var ofRough = await BoulderAsync(h, w, rough.Id);
        var ofOpen = await BoulderAsync(h, w, open.Id);

        Assert.Equal(["6A", "6C", "~6B", "\u2265 7B"], Grades(section.Html).Order(StringComparer.Ordinal));
        Assert.Equal(["6C", "~6B", "\u2265 7B"], section.The<SectionCanvas>().Dots.Select(d => d.Grade!).Order(StringComparer.Ordinal));
        Assert.Contains("aria-label=\"Easiest grade\"", section.Html, StringComparison.Ordinal);
        Assert.Equal(["6C"], Grades(ofHard.Html));
        Assert.DoesNotContain("6A&#x2B; to 6B&#x2B;", ofHard.Html, StringComparison.Ordinal);
        Assert.Equal(["~6B"], Grades(ofRough.Html));
        Assert.Contains("6A&#x2B; to 6B&#x2B;", ofRough.Html, StringComparison.Ordinal);
        Assert.Equal(["\u2265 7B"], Grades(ofOpen.Html));
        Assert.All([ofHard.Html, ofRough.Html], html =>
        {
            Assert.DoesNotContain("Level 5", html, StringComparison.Ordinal);
            Assert.DoesNotContain(Side, html, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task TheGymsMap_TodayAndOnAPastDay_HasTheLevels_AndSendsThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var levels = await GradeLevelKit.EightOnAsync(h, w.GymId, w.Moderator);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var added = await service.AddAsync(w.SectionId, At(2) with { LevelId = levels["5"], SetOn = today.AddDays(-1) });

        var now = (await service.OnMapAsync(w.GymId)).Single(b => b.Id == added.Id);
        var day = await service.OnDayAsync(w.GymId, today);
        var then = PastGymView.Of(day, await service.SectionsAsync(w.GymId), null).OnMap.Single(b => b.Id == added.Id);

        Assert.All([now, then], b => Assert.Equal(("5", false), (b.Level!.Name, b.Level.IsExact)));
        Assert.All([JsonSerializer.Serialize(now), JsonSerializer.Serialize(day)], sent => Assert.Contains("\"exact\":false", sent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AVisitor_SeesTheLevelsToo_AndPlainGradesWhileTheyAreOff()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await GradeLevelKit.GradeAsync(h, w.Red, "6A");
        await GradeLevelKit.GradeAsync(h, w.Outside, "7C");
        var levels = await GradeLevelKit.EightOnAsync(h, w.GymId, w.Climber);
        await SectionBoulderServiceTests.BouldersAs(h, w.Climber).EditAsync(w.Red, new SectionBoulderInput("6A", "red", LevelId: levels["5"]));
        var section = new Dictionary<string, object?> { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId };
        var boulder = new Dictionary<string, object?> { ["GymId"] = w.GymId, ["BoulderId"] = w.Red };

        var list = await VisitAsync<PublicSectionPage>(h, section);
        var page = await VisitAsync<PublicGymBoulderPage>(h, boulder);
        await GradeLevelKit.LevelsAs(h, w.Climber).SwitchOffAsync(w.GymId);
        var listOff = await VisitAsync<PublicSectionPage>(h, section);
        var pageOff = await VisitAsync<PublicGymBoulderPage>(h, boulder);

        Assert.Equal(["5", "8"], Grades(list, "public-boulder-grade").Order());
        Assert.Contains("aria-label=\"Red, 5\"", list, StringComparison.Ordinal);
        Assert.Contains("Level 5: 6A&#x2B; to 6B&#x2B;", page, StringComparison.Ordinal);
        Assert.Matches(Side + "[^>]*>soft<", page);
        Assert.Equal(["6A", "7C"], Grades(listOff, "public-boulder-grade").Order());
        Assert.DoesNotContain("Level", pageOff, StringComparison.Ordinal);
        Assert.DoesNotContain(Side, pageOff, StringComparison.Ordinal);
    }

    // A place in the section, one beside the other.
    private static SectionBoulderInput At(double x) => new(null, "red", Place: new SectionBoulderPlaceChange(new SectionBoulderPlace(x, 2)));

    private static List<string> Grades(string html, string marked = "boulder-grade") =>
        [.. System.Text.RegularExpressions.Regex.Matches(html, $"class=\"{marked}\"[^>]*>([^<]*)<").Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value))];

    private static Task<GymPageKit> SectionAsync(WallTestHarness h, SectionWorld w) => GymPageKit.RenderAsync<SectionPage>(
        h, w.Moderator, $"gyms/{w.GymId}/sections/{w.SectionId}", new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId }, maps: GymMapKit.MapsAs(h, w.Moderator));

    private static Task<GymPageKit> BoulderAsync(WallTestHarness h, SectionWorld w, Guid boulder) => GymPageKit.RenderAsync<SectionBoulderPage>(
        h, w.Moderator, $"gyms/{w.GymId}/boulders/{boulder}", new() { ["GymId"] = w.GymId, ["BoulderId"] = boulder });

    private static async Task<string> VisitAsync<TPage>(WallTestHarness h, Dictionary<string, object?> route)
        where TPage : IComponent =>
        (await GymPageKit.RenderAsync<TPage>(h, null, "public/gyms", route, js: Substitute.For<IJSRuntime>())).Html;
}
