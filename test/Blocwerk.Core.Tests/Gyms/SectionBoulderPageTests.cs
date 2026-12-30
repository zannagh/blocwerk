// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The page of a boulder in a gym's section, and the reader's own results in the section's list.</summary>
public sealed class SectionBoulderPageTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task AClimber_ReadsTheBoulder_AndLogsAndRatesIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var boulder = await AddAsync(h, w, new SectionBoulderInput("6B", "red", "Long reach", Today, "No arete"));
        var climber = await GymKit.AccountAsync(h, "climber");
        await new ClimberKit(h, climber).Feedback.SetRatingAsync(boulder, 4);

        var html = System.Net.WebUtility.HtmlDecode((await RenderAsync(h, climber, w.GymId, boulder)).Html);

        Assert.Contains("Long reach", html, StringComparison.Ordinal);
        Assert.Contains("6B", html, StringComparison.Ordinal);
        Assert.Contains("Red \u00b7 No arete \u00b7 Set ", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/gyms/{w.GymId}/sections/{w.SectionId}\"", html, StringComparison.Ordinal);
        Assert.Equal(3, Count(html, "data-bw-action=\"attempt\""));
        Assert.Equal(5, Count(html, "data-bw-action=\"rating\""));
        Assert.Contains("(1 rating)", html, StringComparison.Ordinal);
        Assert.DoesNotContain("boulder-note", html, StringComparison.Ordinal);
        Assert.DoesNotContain("moderator", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ARating_IsTakenBack_AndTheOthersStay()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await new ClimberKit(h, climber).Feedback.SetRatingAsync(w.BoulderId, 2);
        await new ClimberKit(h, w.Owner).Feedback.SetRatingAsync(w.BoulderId, 4);

        await RenderAsync(h, climber, w.GymId, w.BoulderId, kit => kit.The<SectionBoulderPage>().ClearRatingAsync());
        var after = await new ClimberKit(h, climber).Feedback.GetRatingAsync(w.BoulderId);

        Assert.Equal((4, 1, null), (after.Average, after.Count, after.MyRating));
    }

    [Fact]
    public async Task ThePage_ShowsTheReadersLogs_AndNobodyElses()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (climber, other) = (await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "other"));
        await new ClimberKit(h, other).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Flash);
        var mine = new ClimberKit(h, climber).Attempts;
        SectionBoulderLogs? logs = null;
        var seen = new List<int>();

        var open = await RenderAsync(h, climber, w.GymId, w.BoulderId, async kit =>
        {
            logs = kit.The<SectionBoulderLogs>();
            seen.Add(logs.Listed.Count);

            // What offline-actions.js does after a tap on "Send" has reached the server.
            var log = await mine.LogAttemptAsync(w.BoulderId, AttemptType.Send);
            await kit.The<SectionBoulderPage>().OnOfflineQueueFlushed();
            seen.Add(logs.Listed.Count);
            Assert.Equal(climber.Id, logs.Listed.Single().UserId);

            await logs.DeleteAsync(log.Id);
            seen.Add(logs.Listed.Count);
        });

        Assert.Equal([0, 1, 0], seen);
        Assert.DoesNotContain("result-badge", open.Html, StringComparison.Ordinal);
        Assert.Equal(1, (await ClimberKit.CountAsync(h, w.BoulderId)).Logs);
    }

    [Theory]
    [InlineData("barred", GymClimberAccess.NotNow, false)]
    [InlineData("closed", "This section is closed.", false)]
    [InlineData("taken down", "This boulder was taken down.", false)]
    [InlineData("archived", "This boulder is gone from the wall.", true)]
    public async Task ThePage_SaysWhyNothingCanBeLogged_AndOffersNoButtonThen(string state, string note, bool logs)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        // A closed section is opened by the gym's team only.
        var climber = state == "closed" ? w.Moderator : await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            if (state == "barred")
            {
                db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id });
                await db.SaveChangesAsync();
            }

            // The climber's own boulder, since nobody else but the team sees one that was taken down.
            BoulderTakeDown? down = state == "taken down" ? BoulderTakeDown.ByGym : null;
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, state != "closed"));
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s
                .SetProperty(b => b.CreatedByUserId, climber.Id).SetProperty(b => b.IsArchived, state == "archived").SetProperty(b => b.TakenDown, down));
        }

        var html = System.Net.WebUtility.HtmlDecode((await RenderAsync(h, climber, w.GymId, w.BoulderId)).Html);

        Assert.Contains(note, html, StringComparison.Ordinal);
        Assert.Contains("Added by you", html, StringComparison.Ordinal);
        Assert.Equal(logs, html.Contains("data-bw-action", StringComparison.Ordinal));
        Assert.Equal(state == "archived", html.Contains("?archive=true", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ABoulderOfAnotherGym_OrOfAHiddenOne_OrTakenDown_IsNotFound()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var second = await SectionKit.BoulderAsync(h, w);
        var (other, _) = await GymKit.GymAsync(h, "Another gym");
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == second).ExecuteUpdateAsync(s => s.SetProperty(b => b.TakenDown, BoulderTakeDown.ByGym));
        }

        var wrongGym = (await RenderAsync(h, climber, other, w.BoulderId)).Html;
        var takenDown = (await RenderAsync(h, climber, w.GymId, second)).Html;
        await GymKit.HideAsync(h, w.GymId);
        var hidden = (await RenderAsync(h, climber, w.GymId, w.BoulderId)).Html;

        Assert.All([wrongGym, takenDown, hidden], html =>
        {
            Assert.Contains("Boulder not found.", html, StringComparison.Ordinal);
            Assert.DoesNotContain(" one", html, StringComparison.Ordinal);
            Assert.DoesNotContain("data-bw-action", html, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task TheSectionsList_LeadsToEachBoulder_AndMarksTheReadersOwnBest()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var second = await SectionKit.BoulderAsync(h, w);
        var (climber, other) = (await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "other"));
        var mine = new ClimberKit(h, climber).Attempts;
        await mine.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await mine.LogAttemptAsync(w.BoulderId, AttemptType.Attempt);
        await new ClimberKit(h, other).Attempts.LogAttemptAsync(second, AttemptType.Flash);

        var list = (await SectionBoulderServiceTests.BouldersAs(h, climber).ListAsync(w.SectionId))!;
        var html = (await GymPageKit.RenderAsync<SectionPage>(h, climber, "gyms", new()
        {
            [nameof(SectionPage.GymId)] = w.GymId,
            [nameof(SectionPage.SectionId)] = w.SectionId,
        })).Html;

        Assert.Equal(new KeyValuePair<Guid, AttemptType>(w.BoulderId, AttemptType.Send), Assert.Single(list.Mine));
        Assert.Contains($"href=\"/gyms/{w.GymId}/boulders/{second}\"", html, StringComparison.Ordinal);
        Assert.Equal((1, 0), (Count(html, "aria-label=\"Sent\""), Count(html, "aria-label=\"Flashed\"")));
    }

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    private static async Task<Guid> AddAsync(WallTestHarness h, SectionWorld w, SectionBoulderInput input) =>
        (await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).AddAsync(w.SectionId, input)).Id;

    private static Task<GymPageKit> RenderAsync(WallTestHarness h, User who, Guid gymId, Guid boulderId, Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<SectionBoulderPage>(h, who, $"gyms/{gymId}/boulders/{boulderId}", new()
        {
            [nameof(SectionBoulderPage.GymId)] = gymId,
            [nameof(SectionBoulderPage.BoulderId)] = boulderId,
        }, whileOpen: whileOpen);
}
