// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Attention;
using Blocwerk.Web.State;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Attention;

/// <summary>The page over the real entries, and an answer given from it.</summary>
public sealed class AttentionPageTests
{
    [Fact]
    public async Task TheAdministratorsPage_ShowsTheGroupsInOrder_WithTheirAnswers()
    {
        using var h = new WallTestHarness();
        var world = await AttentionWorld.SeedAsync(h);

        var html = await RenderAsync(h, world.Admin);

        var titles = new[] { "Reports", "People asking", "Photos and products to approve", "New gyms" };
        var at = titles.Select(t => html.IndexOf($"aria-label=\"{t}\"", StringComparison.Ordinal)).ToArray();
        Assert.All(at, i => Assert.True(i >= 0, html));
        Assert.Equal(at.Order(), at);
        Assert.Contains("Each one goes away once somebody has dealt with it.", html);
        Assert.Contains("Another wall", html);
        Assert.DoesNotContain("home wall", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Looks fine", html);
        Assert.Contains("Hide the gym", html);
        Assert.Contains("Approve", html);
    }

    [Fact]
    public async Task WhenNothingWaits_ThePageSaysSo()
    {
        using var h = new WallTestHarness();
        var world = await AttentionWorld.SeedAsync(h);

        var html = await RenderAsync(h, world.Member);

        Assert.Contains("Nothing waits for you", html);
        Assert.DoesNotContain("<button", html);
    }

    [Fact]
    public async Task ASecondAnswer_GetsASentence_AndTheEntryIsGone()
    {
        using var h = new WallTestHarness();
        var world = await AttentionWorld.SeedAsync(h);
        var service = AttentionKit.As(h, world.Admin);
        var shown = (await service.ListAsync()).Entries.Single(e => e.Kind == AttentionKind.NewGym);
        var reply = new AttentionReply(shown, AttentionAnswer.LooksFine);

        Assert.Null(await AttentionKit.Answering(h, world.Admin).AnswerAsync(reply));
        var second = await AttentionKit.Answering(h, world.Admin).AnswerAsync(reply);

        Assert.Equal("Somebody else has looked at this gym already.", second);
        Assert.DoesNotContain((await service.ListAsync()).Entries, e => e.Kind == AttentionKind.NewGym);
    }

    [Fact]
    public async Task ABoulderDeletedBeforeTheTap_GetsASentence()
    {
        using var h = new WallTestHarness();
        var (scenario, admin) = await AttentionFixTests.SectionDisputeAsync(h, "open");
        var shown = (await AttentionKit.As(h, admin).ListAsync()).Entries.Single(e => e.Kind == AttentionKind.DisputedGrade);
        await using (var db = h.CreateContext())
        {
            db.Boulders.Remove((await db.Boulders.FindAsync(scenario.BoulderId))!);
            await db.SaveChangesAsync();
        }

        var said = await AttentionKit.Answering(h, admin).AnswerAsync(new AttentionReply(shown, AttentionAnswer.MoveGrade));

        Assert.Equal(AttentionAnswering.Gone, said);
    }

    [Fact]
    public async Task AStaleMove_AfterSomebodyKeptTheGrade_IsRefused()
    {
        using var h = new WallTestHarness();
        var (scenario, admin) = await AttentionFixTests.SectionDisputeAsync(h, "open");
        var shown = (await AttentionKit.As(h, admin).ListAsync()).Entries.Single(e => e.Kind == AttentionKind.DisputedGrade);
        Assert.Null(await AttentionKit.Answering(h, admin).AnswerAsync(new AttentionReply(shown, AttentionAnswer.KeepGrade)));

        var said = await AttentionKit.Answering(h, admin).AnswerAsync(new AttentionReply(shown, AttentionAnswer.MoveGrade));

        Assert.Equal(GradeVoteService.DecidedMessage, said);
        Assert.Equal("6A", (await scenario.BoulderAsync()).Grade);
    }

    private static async Task<string> RenderAsync(WallTestHarness h, User who)
    {
        var waiting = AttentionKit.As(h, who);
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IAttentionService>(waiting)
            .AddSingleton(AttentionKit.Answering(h, who))
            .AddSingleton(AttentionKit.Count(waiting, who, new AttentionCountCache()))
            .AddSingleton(Substitute.For<IJSRuntime>())
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        return await renderer.RenderAsync<AttentionPage>([]);
    }
}
