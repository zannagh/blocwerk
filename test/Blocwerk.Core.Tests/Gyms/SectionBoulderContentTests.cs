// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Comments, clips and reporting on the page of a boulder in a gym's section, and the ways that lead there.</summary>
public sealed class SectionBoulderContentTests
{
    private const string NoClips = "No beta videos yet.";

    [Fact]
    public async Task ThePage_ShowsWhatOthersWrote_ByNameOnlyWhoShares_AndEachCanBeReported()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await WriteAsync(h, w, "Clara Stein", shares: true, "Heel on the volume");
        await WriteAsync(h, w, "Jonas Berg", shares: false, "Too long for me");
        var climber = await GymKit.AccountAsync(h, "climber");

        var html = await HtmlAsync(h, climber, w);

        Assert.Contains("Heel on the volume", html, StringComparison.Ordinal);
        Assert.Contains("Too long for me", html, StringComparison.Ordinal);
        Assert.Contains("Beta by Clara Stein", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Jonas", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, "class=\"beta-play\"") + Count(html, "class=\"beta-play beta-processing\""));

        // The boulder, two comments and the one clip that is shown. Nobody is offered to be blocked: that would need the account.
        Assert.Equal(4, Count(html, "class=\"content-menu\""));
        Assert.DoesNotContain("Delete comment", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Block ", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhoRunsTheGym_DeletesAnybodysCommentAndClip_AClimberOnlyTheirOwn(bool runs)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await WriteAsync(h, w, "Clara Stein", shares: true, "Heel on the volume");
        var climber = await WriteAsync(h, w, "climber", shares: false, "My own");

        var html = await HtmlAsync(h, runs ? w.Moderator : climber, w);

        // The moderator is not shown the climber's clip, as nobody is.
        Assert.Equal(runs ? 2 : 1, Count(html, "aria-label=\"Delete comment\""));
        Assert.Equal(1, Count(html, "aria-label=\"Delete beta\""));
    }

    [Fact]
    public async Task WhoIsBarred_WritesNothing_AndStillTakesTheirOwnAway()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await WriteAsync(h, w, "Clara Stein", shares: true, "Heel on the volume");
        var climber = await WriteAsync(h, w, "climber", shares: false, "My own");
        var open = await HtmlAsync(h, climber, w);
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        var barred = await HtmlAsync(h, climber, w);

        foreach (var part in new[] { "comment-form", "beta-add", "naming-hint" })
        {
            Assert.Contains(part, open, StringComparison.Ordinal);
            Assert.DoesNotContain(part, barred, StringComparison.Ordinal);
        }

        Assert.Equal(1, Count(barred, "aria-label=\"Delete comment\""));
        Assert.Equal(1, Count(barred, "aria-label=\"Delete beta\""));
        Assert.Contains("Heel on the volume", barred, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("barred")]
    [InlineData("closed")]
    public async Task WhereNothingCanBeWritten_OnesOwnStarsAndVoteAreTakenBack(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var mine = new ClimberKit(h, climber);
        await mine.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await mine.Feedback.SetRatingAsync(w.BoulderId, 4);
        await GymSectionGradeTests.As(h, climber).CastAsync(w.BoulderId, 1, "6B", seen: null);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, state != "closed"));
            if (state == "barred")
            {
                db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id });
                await db.SaveChangesAsync();
            }
        }

        var before = await HtmlAsync(h, climber, w, async kit =>
        {
            await kit.The<SectionBoulderPage>().ClearRatingAsync();
            var votes = kit.The<GradeVotes>();
            await votes.VoteAsync(Assert.Single(votes.Blocks), null);
        });
        var after = await HtmlAsync(h, climber, w);

        foreach (var part in new[] { "aria-label=\"Clear your rating\"", "Your vote: 6B", "Take my vote back" })
        {
            Assert.Contains(part, before, StringComparison.Ordinal);
            Assert.DoesNotContain(part, after, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("data-bw-action", before, StringComparison.Ordinal);
        await using var left = h.CreateContext();
        Assert.False(await left.BoulderRatings.IgnoreQueryFilters().AnyAsync() || await left.GradeVotes.IgnoreQueryFilters().AnyAsync());
    }

    [Fact]
    public async Task ALateAnswerForTheBoulderBefore_IsDropped()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var second = await SectionKit.BoulderAsync(h, w);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == second).ExecuteUpdateAsync(s => s.SetProperty(b => b.Name, "The second"));
        }

        var climber = await GymKit.AccountAsync(h, "climber");
        var real = SectionBoulderServiceTests.BouldersAs(h, climber);
        var (first, next) = ((await real.GetAsync(w.BoulderId))!, (await real.GetAsync(second))!);
        var late = new TaskCompletionSource<SectionBoulderDetail?>();
        var boulders = Substitute.For<ISectionBoulderService>();
        boulders.GetAsync(w.BoulderId, Arg.Any<CancellationToken>()).Returns(first);
        boulders.GetAsync(second, Arg.Any<CancellationToken>()).Returns(next);

        await GymPageKit.RenderAsync<SectionBoulderPage>(h, climber, "gyms", Parameters(w, w.BoulderId), boulders: boulders, whileOpen: async kit =>
        {
            var page = kit.The<SectionBoulderPage>();
            boulders.GetAsync(w.BoulderId, Arg.Any<CancellationToken>()).Returns(late.Task);
            var reading = page.OnOfflineQueueFlushed();
            await page.SetParametersAsync(ParameterView.FromDictionary(Parameters(w, second)));
            late.SetResult(first);
            await reading;
            Assert.Equal("The second", page.Shown?.Boulder.Name);
        });
    }

    [Fact]
    public async Task ABoulderNobodyFilmed_SaysSo_WhereNothingCanBeAdded()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var open = await HtmlAsync(h, climber, w);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        }

        var closed = await HtmlAsync(h, climber, w);

        Assert.DoesNotContain(NoClips, open, StringComparison.Ordinal);
        Assert.Contains(NoClips, closed, StringComparison.Ordinal);
    }

    // The hint has to be what another reader gets, so both are read here.
    [Theory]
    [InlineData(false, false, SectionNaming.MadeUp)]
    [InlineData(true, true, SectionNaming.Named)]
    [InlineData(false, true, SectionNaming.LeftOut)]
    public async Task TheHint_SaysWhatOthersSee(bool shares, bool sharedBefore, SectionNaming expected)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await WriteAsync(h, w, "Clara Stein", shares, "Heel on the volume");
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == climber.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharedInfoInGymsBefore, sharedBefore));
        }

        var own = await HtmlAsync(h, climber, w);
        var others = await HtmlAsync(h, await GymKit.AccountAsync(h, "other"), w);

        Assert.Contains(SectionNamingHint.TextFor(expected), own, StringComparison.Ordinal);
        Assert.Contains("/profile?tab=account#gym-sharing-section", own, StringComparison.Ordinal);
        Assert.Equal(expected != SectionNaming.LeftOut, others.Contains("Heel on the volume", StringComparison.Ordinal));
        Assert.Equal(expected == SectionNaming.Named, others.Contains("Clara Stein", StringComparison.Ordinal));
        Assert.Equal(expected == SectionNaming.Named, others.Contains("Beta by", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("open", true)]
    [InlineData("hidden", false)]
    [InlineData("another wall", false)]
    public async Task AnOldAddressOfAWall_LeadsToTheBouldersPage_OnlyWhereItCanBeRead(string state, bool leads)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        if (state == "hidden")
        {
            await GymKit.HideAsync(h, w.GymId);
        }

        var wall = state == "another wall" ? h.WallId : w.SectionId;
        var old = $"walls/{wall}/boulders/{w.BoulderId}";
        var kit = await GymPageKit.RenderAsync<BoulderDetail>(h, climber, old, new()
        {
            [nameof(BoulderDetail.WallId)] = wall,
            [nameof(BoulderDetail.BoulderId)] = w.BoulderId,
        });

        Assert.Equal("http://localhost/" + (leads ? SectionBoulderPage.Href(w.GymId, w.BoulderId).TrimStart('/') : old), kit.Navigation.Uri);
    }

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    private static async Task<User> WriteAsync(WallTestHarness h, SectionWorld w, string name, bool shares, string text)
    {
        var who = await GymSectionNamesTests.PersonAsync(h, name, shares);
        var kit = new ClimberKit(h, who);
        await kit.Comments.AddCommentAsync(w.BoulderId, text);
        await kit.AddVideoAsync(w.BoulderId);
        await ClimberKit.ConvertedAsync(h);
        return who;
    }

    private static Dictionary<string, object?> Parameters(SectionWorld w, Guid boulderId) => new()
    {
        [nameof(SectionBoulderPage.GymId)] = w.GymId,
        [nameof(SectionBoulderPage.BoulderId)] = boulderId,
    };

    private static async Task<string> HtmlAsync(WallTestHarness h, User who, SectionWorld w, Func<GymPageKit, Task>? whileOpen = null) =>
        System.Net.WebUtility.HtmlDecode((await GymPageKit.RenderAsync<SectionBoulderPage>(
            h, who, $"gyms/{w.GymId}/boulders/{w.BoulderId}", Parameters(w, w.BoulderId), whileOpen: whileOpen)).Html);
}
