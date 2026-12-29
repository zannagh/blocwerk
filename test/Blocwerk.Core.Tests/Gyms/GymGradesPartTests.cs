// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Components.Pages.Gyms;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The table of a gym's grades as its people change it on the page.</summary>
public sealed class GymGradesPartTests
{
    [Fact]
    public void ALevelAddedOnTop_ClosesAnOpenTop_AndTheTableCanStillBeSaved()
    {
        var rows = GradeLevelDraft.Add(GradeLevelRules.Eight);

        Assert.Equal(("7B", "7B", "9", "7B+", null), (rows[^2].From, rows[^2].To, rows[^1].Name, rows[^1].From, rows[^1].To));
        Assert.Equal(rows, GradeLevelRules.Checked(rows));
    }

    [Fact]
    public async Task AGym_StartsWithEight_SwitchesOn_AndIsAskedBeforeGradesChange()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var given = new Dictionary<string, object?> { [nameof(GymGradesPart.GymId)] = w.GymId };
        var (asked, saved) = (string.Empty, string.Empty);

        await GymPageKit.RenderAsync<GymGradesPart>(h, w.Moderator, $"gyms/{w.GymId}/settings", given, whileOpen: async open =>
        {
            await open.TapAsync<GymGradesPart>(p => p.UseEightAsync());
            await open.TapAsync<GymGradesPart>(p =>
            {
                p.AskToSwitchOn();
                return Task.CompletedTask;
            });
            await open.TapAsync<GymGradesSwitchOn>(s => s.ChooseAsync(false));
            await open.TapAsync<GymGradesSwitchOn>(s => s.SwitchOnAsync());
            var part = open.The<GymGradesPart>();
            await open.TapAsync<GymGradesPart>(p => p.ChangeAsync(4, p.Rows[4] with { CountsAs = "6B+" }));
            asked = open.HtmlNow();
            await open.TapAsync<GymGradesPart>(p => p.ConfirmAsync());
            Assert.Null(part.Error);
            saved = open.HtmlNow();
        });

        Assert.Contains("1 boulder changes from 6B to 6B&#x2B;", asked, StringComparison.Ordinal);
        Assert.Contains("Retire", saved, StringComparison.Ordinal);
        Assert.Equal("6B+", (await GradeLevelKit.BoulderAsync(h, w.BoulderId)).Grade);
    }

    [Theory]
    [InlineData("6C", "6B+", "6B", "6C", "6C", "6C")]
    [InlineData("4", "6B+", "6C+", "4", "6B+", "6B+")]
    [InlineData("6A+", null, "6B", "6A+", null, "6A+")]
    public void AChangedRange_KeepsWhatItCountsAsInside(
        string from, string? to, string countsAs, string expectedFrom, string? expectedTo, string expectedCountsAs)
    {
        var rows = GradeLevelDraft.Change(GradeLevelRules.Eight, 7, new GradeLevelRow(null, "8", from, to, countsAs));

        Assert.Equal((expectedFrom, expectedTo, expectedCountsAs), (rows[7].From, rows[7].To, rows[7].CountsAs));
    }
}
