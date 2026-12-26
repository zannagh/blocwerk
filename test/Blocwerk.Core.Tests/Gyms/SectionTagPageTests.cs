// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A section's page filtered to one style.</summary>
public sealed class SectionTagPageTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly SectionTag Dynamic = new(BoulderStyle.Dynamic, BoulderHoldType.None);

    [Fact]
    public async Task APickedStyle_ListsTheGymsWordFirst_ThenTheClimbers_WithTheirNumbers()
    {
        using var h = new WallTestHarness();
        var w = await WorldAsync(h);

        await RenderAsync(h, w, async kit =>
        {
            Assert.Contains("<optgroup label=\"Styles\">", kit.HtmlNow(), StringComparison.Ordinal);

            await kit.TapAsync<SectionFilter>(f => f.LikeAsync(Dynamic));
            var all = kit.HtmlNow();
            InOrder(all, "The gym says dynamic", "Gym new", "Gym old", "Climbers say dynamic", "Voted three", "3 climbers", "Voted one", "1 climber<");
            Assert.DoesNotContain("Red one", all, StringComparison.Ordinal);
            Assert.DoesNotMatch("class=\"section-set\"[^>]*>Set ", all);

            await kit.TapAsync<SectionFilter>(f => f.PickAsync("red"));
            var red = kit.HtmlNow();
            InOrder(red, "Gym old", "Voted three");
            Assert.DoesNotContain("Gym new", red, StringComparison.Ordinal);
            Assert.DoesNotContain("Voted one", red, StringComparison.Ordinal);

            await kit.TapAsync<SectionFilter>(f => f.PickAsync("red"));
            await kit.TapAsync<SectionFilter>(f => f.LikeAsync(null));
            var any = kit.HtmlNow();
            Assert.Contains("Red one", any, StringComparison.Ordinal);
            Assert.DoesNotContain("climber", any, StringComparison.Ordinal);
            Assert.Matches("class=\"section-set\"[^>]*>Set ", any);
        });
    }

    private static void InOrder(string html, params string[] words)
    {
        var at = words.Select(word => html.IndexOf(word, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, at);
        Assert.Equal(at.Order(), at);
    }

    // Beside the plain "Red one": two the gym calls dynamic, one with three climbers saying so and one with one.
    private static async Task<SectionWorld> WorldAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        await AddAsync(h, w, "Gym old", "red", 9, BoulderStyle.Dynamic);
        await AddAsync(h, w, "Gym new", "blue", 2, BoulderStyle.Dynamic);
        var three = await AddAsync(h, w, "Voted three", "red", 9, BoulderStyle.None);
        var one = await AddAsync(h, w, "Voted one", "blue", 1, BoulderStyle.None);
        foreach (var (boulder, name) in new[] { (three, "a"), (three, "b"), (three, "c"), (one, "d") })
        {
            await StyleKit.VoterAsync(h, w with { BoulderId = boulder }, name, BoulderStyle.Dynamic);
        }

        return w;
    }

    private static async Task<Guid> AddAsync(WallTestHarness h, SectionWorld w, string name, string color, int daysAgo, BoulderStyle styles)
    {
        var added = await SectionBoulderServiceTests.BouldersAs(h, w.Moderator)
            .AddAsync(w.SectionId, new SectionBoulderInput("6A", color, name, Today.AddDays(-daysAgo)));
        await using var db = h.CreateContext();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == added.Id).ExecuteUpdateAsync(s => s.SetProperty(b => b.Styles, styles));
        return added.Id;
    }

    private static Task<GymPageKit> RenderAsync(WallTestHarness h, SectionWorld w, Func<GymPageKit, Task> whileOpen) =>
        GymPageKit.RenderAsync<SectionPage>(
            h,
            w.Owner,
            $"gyms/{w.GymId}/sections/{w.SectionId}",
            new() { [nameof(SectionPage.GymId)] = w.GymId, [nameof(SectionPage.SectionId)] = w.SectionId },
            whileOpen: whileOpen);
}
