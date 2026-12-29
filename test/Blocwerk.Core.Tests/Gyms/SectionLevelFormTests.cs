// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Components.Pages.Gyms;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The form of a section's boulder in a gym with grades of its own: a level is picked, and only what was picked is sent.</summary>
public sealed class SectionLevelFormTests
{
    private const string More = "More exact, if you know";

    [Fact]
    public async Task Adding_AsksForALevel_AndAnExactGradeOnlyIfKnown()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        await AddPageAsync(h, w, w.Moderator, async open =>
        {
            var (page, form) = (open.The<SectionBoulderAdd>(), open.The<SectionBoulderForm>());
            Assert.Contains("Pick the colour and the level", open.HtmlNow(), StringComparison.Ordinal);
            Assert.Contains(More, open.HtmlNow(), StringComparison.Ordinal);
            await form.PickColorAsync("red");
            Assert.False(form.IsComplete);

            await open.TapAsync<SectionLevelPick>(p => p.PickAsync(levels["5"]));
            Assert.Equal((levels["5"], null), (form.Input().LevelId, form.Input().Grade));
            Assert.Contains("Level 5: 6A&#x2B; to 6B&#x2B;", open.HtmlNow(), StringComparison.Ordinal);
            await page.AddAsync();
            Assert.Equal("Added: Red, 5", page.Said);
            Assert.False(form.IsComplete);

            await form.PickColorAsync("red");
            await open.TapAsync<SectionLevelPick>(p => p.PickAsync(levels["5"]));
            await open.TapAsync<SectionLevelPick>(p => p.PickGradeAsync("7A"));
            Assert.Equal((levels["5"], "7A"), (form.Input().LevelId, form.Input().Grade));
            Assert.Contains("its page says \"hard\"", open.HtmlNow().Replace("&quot;", "\"", StringComparison.Ordinal), StringComparison.Ordinal);

            // Four grades apart, but of the same level.
            Assert.Equal(page.Added[0].Id, Assert.Single(page.Similar).Id);
            Assert.Contains("about the same level", open.HtmlNow(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task AClimber_PicksTheLevel_AndIsOfferedNoExactGrade()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        await AddPageAsync(h, w, await GymKit.AccountAsync(h, "climber"), async open =>
        {
            Assert.DoesNotContain(More, open.HtmlNow(), StringComparison.Ordinal);
            await open.The<SectionBoulderForm>().PickColorAsync("red");
            await open.TapAsync<SectionLevelPick>(p => p.PickAsync(levels["8"]));
            await open.The<SectionBoulderAdd>().AddAsync();
            Assert.Equal((null, "Added: Red, 8"), (open.The<SectionBoulderAdd>().Error, open.The<SectionBoulderAdd>().Said));
        });
    }

    [Fact]
    public async Task WithTheGradesOff_TheFormAsksForAGrade()
    {
        using var h = new WallTestHarness();
        var (w, _) = await OnAsync(h);
        await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);

        var html = (await AddPageAsync(h, w, w.Moderator, _ => Task.CompletedTask)).Html;

        Assert.Contains("Pick the colour and the grade", html, StringComparison.Ordinal);
        Assert.Contains("grade-pad-grid", html, StringComparison.Ordinal);
        Assert.DoesNotContain("level-pick", html, StringComparison.Ordinal);
    }

    /// <summary>Taps on a boulder of level 5: a digit is a level, "rough" takes the exact grade back, anything else is a grade.</summary>
    [Theory]
    [InlineData("6C", "", "5", "6C", true)]
    [InlineData("6C", "5", "5", "6C", true)]
    [InlineData("6C", "6,5", "5", "6C", true)]
    [InlineData("6C", "6", "6", "6C", false)]
    [InlineData("6C", "4", "4", "6A", false)]
    [InlineData("6C", "rough", "5", "6B", false)]
    [InlineData("6C", "7A", "7", "7A", true)]
    [InlineData(null, "", "5", "6B", false)]
    [InlineData(null, "5", "5", "6B", false)]
    [InlineData(null, "6B", "5", "6B", true)]
    [InlineData(null, "6B+", "5", "6B+", true)]
    [InlineData(null, "7A", "7", "7A", true)]
    [InlineData(null, "7A,5", "5", "7A", true)]
    public async Task WhatEditingShows_IsWhatIsSaved_AndNothingPickedChangesNothing(string? had, string taps, string level, string counts, bool exact)
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var boulder = await SectionBoulderServiceTests.BouldersAs(h, w.Moderator)
            .AddAsync(w.SectionId, new SectionBoulderInput(had, "red", LevelId: levels["5"]));
        (Guid? Level, string? Grade) shown = default;

        await EditPageAsync(h, w, w.Moderator, boulder.Id, async open =>
        {
            foreach (var tap in taps.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                await open.TapAsync<SectionLevelPick>(p =>
                    levels.TryGetValue(tap, out var id) ? p.PickAsync(id) : tap == "rough" ? p.TakeGradeBackAsync() : p.PickGradeAsync(tap));
            }

            var form = open.The<SectionBoulderForm>();
            shown = (form.LevelId, form.Grade);
            if (taps.Length == 0)
            {
                Assert.Equal((null, null), (form.Input().LevelId, form.Input().Grade));
            }

            await open.The<SectionBoulderEdit>().SaveAsync();
            Assert.Null(open.The<SectionBoulderEdit>().Error);
        });

        var stored = await GradeLevelKit.BoulderAsync(h, boulder.Id);
        Assert.Equal((levels[level], counts, exact), (stored.GradeLevelId!.Value, stored.Grade, stored.GradeIsExact));
        Assert.Equal((stored.GradeLevelId, stored.Grade), shown);
    }

    [Fact]
    public async Task ARetiredLevel_IsOfferedOnlyToTheBoulderThatHasIt_AndAClimberChangesNone()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = await GymKit.AccountAsync(h, "climber");
        var own = await SectionBoulderServiceTests.BouldersAs(h, climber).AddAsync(w.SectionId, new SectionBoulderInput(null, "red", LevelId: levels["5"]));
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, (await GradeLevelKit.RowsAsync(table, w.GymId)).Where(r => r.Name != "5").ToList());
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);

        var forNew = (await service.ListAsync(w.SectionId))!.Levels!;
        var forIt = (await service.GetAsync(own.Id))!.Levels!;
        var page = await EditPageAsync(h, w, climber, own.Id, _ => Task.CompletedTask);

        Assert.Equal(["1", "2", "3", "4", "6", "7", "8"], forNew.Select(l => l.Name));
        Assert.Contains(forIt, l => l.Name == "5");
        Assert.Contains("The gym's team decides the grade", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("level-pick", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExactGradePickedFirst_MarksItsLevel_WhichCanStillBeChanged()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        await AddPageAsync(h, w, w.Moderator, async open =>
        {
            var form = open.The<SectionBoulderForm>();
            await form.PickColorAsync("red");
            await open.TapAsync<SectionLevelPick>(p => p.PickGradeAsync("7A"));
            Assert.Equal((levels["7"], null, "7A"), (form.LevelId, form.Input().LevelId, form.Input().Grade));
            Assert.Contains("Climbers who see Font read 7A.", open.HtmlNow(), StringComparison.Ordinal);
            Assert.Contains("More exact, if you know: 7A", open.HtmlNow(), StringComparison.Ordinal);

            await open.TapAsync<SectionLevelPick>(p => p.PickAsync(levels["5"]));
            Assert.Equal((levels["5"], "7A"), (form.Input().LevelId, form.Input().Grade));
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GradesSwitchedOffWhileTheFormIsOpen_IsSaid_AndTheFormThenAsksForAGrade(bool adding)
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var boulder = await SectionBoulderServiceTests.BouldersAs(h, w.Moderator)
            .AddAsync(w.SectionId, new SectionBoulderInput(null, "blue", LevelId: levels["5"]));
        Func<GymPageKit, Task> whileOpen = async open =>
        {
            var form = open.The<SectionBoulderForm>();
            await form.PickColorAsync("red");
            await open.TapAsync<SectionLevelPick>(p => p.PickAsync(levels["6"]));
            await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);

            var error = adding ? await AddedAsync(open) : await SavedAsync(open);

            Assert.EndsWith(GymGradeLevelService.ChangedMessage, error, StringComparison.Ordinal);
            Assert.Contains("grade-pad-grid", open.HtmlNow(), StringComparison.Ordinal);
            Assert.DoesNotContain("level-pick", open.HtmlNow(), StringComparison.Ordinal);
            Assert.Equal(("red", null), (form.Color, form.Input().LevelId));
        };

        _ = adding ? await AddPageAsync(h, w, w.Moderator, whileOpen) : await EditPageAsync(h, w, w.Moderator, boulder.Id, whileOpen);
    }

    [Fact]
    public void OnTheVScale_WhatIsShownBesideANewlyPickedLevel_IsWhatIsStored()
    {
        var five = new GymGradeLevel { GymId = Guid.NewGuid(), Name = "A", From = "5", To = "5+", CountsAs = "5+" };
        var six = new GymGradeLevel { GymId = five.GymId, Position = 1, Name = "B", From = "6A", To = "6B", CountsAs = "6A" };
        var choice = new LevelChoice([five, six]);

        choice.PickGrade("V2");
        Assert.Equal(("5+", "5+", five.Id), (choice.Meant, choice.GradeToSend, choice.LevelId));

        choice.Pick(six.Id);
        Assert.Equal(("6A", "6A"), (choice.Meant, choice.GradeToSend));
    }

    [Fact]
    public void OnTheVScale_ALabelThatReadsAsTheRoughGrade_MakesThatOneExact()
    {
        var four = new GymGradeLevel { GymId = Guid.NewGuid(), Name = "4", From = "5+", To = "6A+", CountsAs = "6A" };
        var choice = new LevelChoice([four], new(four.Id, "4", "5+", "6A+", false), "6A");
        Assert.Equal((null, null, null), (choice.Shown(false), choice.LevelToSend, choice.GradeToSend));

        choice.PickGrade("V2");

        Assert.Equal(("V2", four.Id, "6A"), (choice.Shown(false), choice.LevelToSend, choice.GradeToSend));
    }

    // The section's gym with the eight levels on, and their ids by name.
    private static async Task<(SectionWorld World, Dictionary<string, Guid> Levels)> OnAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        return (w, await GradeLevelKit.EightOnAsync(h, w.GymId, w.Moderator));
    }

    private static async Task<string?> AddedAsync(GymPageKit open)
    {
        await open.TapAsync<SectionBoulderAdd>(p => p.AddAsync());
        return open.The<SectionBoulderAdd>().Error;
    }

    private static async Task<string?> SavedAsync(GymPageKit open)
    {
        await open.TapAsync<SectionBoulderEdit>(p => p.SaveAsync());
        return open.The<SectionBoulderEdit>().Error;
    }

    private static Task<GymPageKit> AddPageAsync(WallTestHarness h, SectionWorld w, User who, Func<GymPageKit, Task> whileOpen) =>
        GymPageKit.RenderAsync<SectionBoulderAdd>(
            h, who, $"gyms/{w.GymId}/sections/{w.SectionId}/add", new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId }, whileOpen: whileOpen);

    private static Task<GymPageKit> EditPageAsync(WallTestHarness h, SectionWorld w, User who, Guid boulder, Func<GymPageKit, Task> whileOpen) =>
        GymPageKit.RenderAsync<SectionBoulderEdit>(
            h, who, $"gyms/{w.GymId}/boulders/{boulder}/edit", new() { ["GymId"] = w.GymId, ["BoulderId"] = boulder }, whileOpen: whileOpen);
}
