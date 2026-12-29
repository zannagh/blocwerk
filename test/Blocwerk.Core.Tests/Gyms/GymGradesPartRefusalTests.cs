// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Components.Pages.Gyms;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The table of a gym's grades when a change cannot be taken.</summary>
public sealed class GymGradesPartRefusalTests
{
    [Fact]
    public async Task WhileTheLevelsAreBeingSwitchedOn_TheTableIsOnlyRead()
    {
        using var h = new WallTestHarness();
        var w = await StartedAsync(h);

        await RenderAsync(h, w, async open =>
        {
            var part = open.The<GymGradesPart>();
            await open.TapAsync<GymGradesPart>(p =>
            {
                p.AskToSwitchOn();
                return Task.CompletedTask;
            });
            await open.TapAsync<GymGradesPart>(p => p.ChangeAsync(0, p.Rows[0] with { Name = "Yellow" }));

            Assert.Equal("1", part.Rows[0].Name);
            Assert.Contains("cannot be changed while this list is open", open.HtmlNow(), StringComparison.Ordinal);
            Assert.DoesNotContain("Remove level", open.HtmlNow(), StringComparison.Ordinal);
            Assert.DoesNotContain("Add level", open.HtmlNow(), StringComparison.Ordinal);
        });

        Assert.Equal("1", (await GradeLevelKit.RowsAsync(GradeLevelKit.LevelsAs(h, w.Moderator), w.GymId))[0].Name);
    }

    [Fact]
    public async Task ATableChangedByAnother_DropsTheList_AndSaysWhy()
    {
        using var h = new WallTestHarness();
        var w = await StartedAsync(h);

        await RenderAsync(h, w, async open =>
        {
            await open.TapAsync<GymGradesPart>(p =>
            {
                p.AskToSwitchOn();
                return Task.CompletedTask;
            });
            await open.TapAsync<GymGradesSwitchOn>(s => s.ChooseAsync(false));
            var other = GradeLevelKit.LevelsAs(h, w.Owner);
            var rows = await GradeLevelKit.RowsAsync(other, w.GymId);
            rows[0] = rows[0] with { Name = "Yellow" };
            await other.SaveNowAsync(w.GymId, rows);

            var panel = open.The<GymGradesSwitchOn>();
            await open.TapAsync<GymGradesSwitchOn>(s => s.SwitchOnAsync());

            Assert.Null(panel.Boulders);
            Assert.Equal(GymGradesSwitchOn.StaleMessage, panel.Note);
            Assert.Equal("Yellow", open.The<GymGradesPart>().Rows[0].Name);
        });

        Assert.False((await GradeLevelKit.LevelsAs(h, w.Moderator).GetAsync(w.GymId)).IsOn);
    }

    [Fact]
    public async Task ARefusedChange_IsSaidAtItsRow_AndStoresNothing()
    {
        using var h = new WallTestHarness();
        var w = await StartedAsync(h);

        await RenderAsync(h, w, async open =>
        {
            var part = open.The<GymGradesPart>();
            await open.TapAsync<GymGradesPart>(p => p.ChangeAsync(1, p.Rows[1] with { Name = "1" }));

            Assert.Equal(1, part.ErrorRow);
            Assert.Contains(GradeLevelRules.NameMessage, part.Error, StringComparison.Ordinal);
            Assert.Equal("2", part.Rows[1].Name);
        });
    }

    [Fact]
    public async Task ARefusalForARowThatIsGone_IsSaidAboveTheTable()
    {
        using var h = new WallTestHarness();
        var w = await StartedAsync(h);

        await RenderAsync(h, w, async open =>
        {
            var part = open.The<GymGradesPart>();
            var other = GradeLevelKit.LevelsAs(h, w.Owner);
            await other.SaveNowAsync(w.GymId, (await GradeLevelKit.RowsAsync(other, w.GymId)).SkipLast(1).ToList());

            await open.TapAsync<GymGradesPart>(p => p.ChangeAsync(7, p.Rows[7] with { Name = "Black" }));

            Assert.Null(part.ErrorRow);
            Assert.Contains(GymGradeLevelService.ChangedMessage, part.Error, StringComparison.Ordinal);
            Assert.Equal(7, part.Rows.Count);
        });
    }

    [Fact]
    public async Task ATableThatCannotBeReadAgain_IsNotShown_AndNothingIsClaimedUnchanged()
    {
        using var h = new WallTestHarness();
        var w = await StartedAsync(h);
        var stored = await GradeLevelKit.LevelsAs(h, w.Moderator).GetAsync(w.GymId);
        var levels = Substitute.For<IGymGradeLevelService>();
        levels.GetAsync(w.GymId).Returns(stored);
        levels.PreviewAsync(w.GymId, Arg.Any<IReadOnlyList<GradeLevelRow>>()).Returns([]);

        await RenderAsync(
            h,
            w,
            async open =>
            {
                var part = open.The<GymGradesPart>();
                levels.GetAsync(w.GymId).ThrowsAsync(new TimeoutException());
                await open.TapAsync<GymGradesPart>(p => p.ChangeAsync(0, p.Rows[0] with { Name = "Yellow" }));

                Assert.Null(part.Table);
                Assert.Equal(GymGradesPart.UnreadMessage, part.Error);
                Assert.Contains("Try again", open.HtmlNow(), StringComparison.Ordinal);
            },
            levels);
    }

    private static async Task<SectionWorld> StartedAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        await GradeLevelKit.LevelsAs(h, w.Moderator).SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        return w;
    }

    private static Task<GymPageKit> RenderAsync(
        WallTestHarness h, SectionWorld w, Func<GymPageKit, Task> open, IGymGradeLevelService? levels = null) =>
        GymPageKit.RenderAsync<GymGradesPart>(
            h, w.Moderator, $"gyms/{w.GymId}/settings", new() { [nameof(GymGradesPart.GymId)] = w.GymId }, whileOpen: open, levels: levels);
}
