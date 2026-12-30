// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.Gyms;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Where a gym's people find the switch for grades of their own.</summary>
public sealed class GymGradesSettingsTests
{
    [Fact]
    public async Task TheGymsOwnGrades_AreSwitchedInTheSettings_ByModeratorsToo()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var given = new Dictionary<string, object?> { [nameof(GymSettings.GymId)] = w.GymId };
        var stranger = await GymKit.AccountAsync(h, "stranger");

        var outside = await GymPageKit.RenderAsync<GymSettings>(h, stranger, $"gyms/{w.GymId}/settings", given);
        await GymPageKit.RenderAsync<GymSettings>(h, w.Moderator, $"gyms/{w.GymId}/settings", given, whileOpen: async open =>
        {
            Assert.Contains("Off. Boulders show plain Font or V.", open.HtmlNow(), StringComparison.Ordinal);
            await open.TapAsync<GymGradesPart>(part => part.UseEightAsync());
            await open.TapAsync<GymGradesPart>(part =>
            {
                part.AskToSwitchOn();
                return Task.CompletedTask;
            });
            await open.TapAsync<GymGradesSwitchOn>(list => list.ChooseAsync(true));
            await open.TapAsync<GymGradesSwitchOn>(list => list.SwitchOnAsync());
            Assert.Contains("On. Boulders carry your levels.", open.HtmlNow(), StringComparison.Ordinal);
        });

        Assert.DoesNotContain("Grades of this gym", outside.Html, StringComparison.Ordinal);
        Assert.True((await GradeLevelKit.LevelsAs(h, w.Moderator).GetAsync(w.GymId)).IsOn);
    }
}
