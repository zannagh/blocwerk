// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Tests.Grades;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using GradeDiscussion = Blocwerk.Web.Components.Shared.GradeDiscussion;

namespace Blocwerk.Core.Tests.Live;

/// <summary>A grade discussion follows other people's messages while the page is open, without touching what is being typed.</summary>
public sealed class LiveGradeDiscussionTests
{
    [Fact]
    public async Task OnAWall_AMessageArrives_AndLeavesAgain_AndTheTypedTextStays()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h);
        var (talker, reader) = (await s.ClimberAsync("talker"), await s.ClimberAsync("reader"));
        await s.VoteAsync(talker, "6B");
        await s.VoteAsync(reader, "6B");
        var blocks = await s.As(reader).GetAsync(s.BoulderId);
        await using var world = await LiveWorld.StartAsync(h);
        var circuit = world.Open(reader);
        await using var page = await LivePage<GradeDiscussion>.OpenAsync(
            x => x.AddSingleton(circuit.Cache).AddSingleton<IGradeDisputeThreadService>(Discussions(h, reader)),
            new() { ["BoulderId"] = s.BoulderId, ["WallId"] = h.WallId, ["Blocks"] = blocks });
        page.Type("_draft", "I was about to say");

        var theirs = Discussions(h, talker);
        var message = await theirs.PostAsync(s.BoulderId, 1, "The top is far.");
        await page.ShowsAsync("The top is far.");
        Assert.Contains("I was about to say", page.Html, StringComparison.Ordinal);

        await theirs.DeleteAsync(message.Id);
        await page.NoLongerShowsAsync("The top is far.");
    }

    [Fact]
    public async Task ADiscussionThatCloses_KeepsTheTypedText()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h);
        var talker = await s.ClimberAsync("talker");
        await s.VoteAsync(talker, "6B");
        var blocks = await s.As(h.Owner).GetAsync(s.BoulderId);
        await using var world = await LiveWorld.StartAsync(h);
        var circuit = world.Open(h.Owner);
        await using var page = await LivePage<GradeDiscussion>.OpenAsync(
            x => x.AddSingleton(circuit.Cache).AddSingleton<IGradeDisputeThreadService>(Discussions(h, h.Owner)),
            new() { ["BoulderId"] = s.BoulderId, ["WallId"] = h.WallId, ["Blocks"] = blocks });
        await page.ShowsAsync("Grade discussion");
        page.Type("_draft", "I was about to say");

        await s.As(talker).WithdrawAsync(s.BoulderId, 1);

        await page.ShowsAsync("Not sent");
        await page.ShowsAsync("Discussion closed");
        Assert.Contains("I was about to say", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InASection_AMessageArrives_AndTheVotesFollow()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (talker, reader) = (await GymKit.AccountAsync(h, "talker"), await GymKit.AccountAsync(h, "reader"));
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == w.BoulderId)
                .ExecuteUpdateAsync(x => x.SetProperty(b => b.Grade, "6A").SetProperty(b => b.CreatedByUserId, w.Owner.Id));
        }

        await new ClimberKit(h, talker).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await using var world = await LiveWorld.StartAsync(h);
        var circuit = world.Open(reader);

        await GymPageKit.RenderAsync<SectionBoulderPage>(
            h,
            reader,
            $"gyms/{w.GymId}/boulders/{w.BoulderId}",
            new() { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId },
            more: x => x.AddSingleton(circuit.Cache).AddSingleton<IGradeDisputeThreadService>(Discussions(h, reader)),
            whileOpen: async kit =>
            {
                Assert.DoesNotContain("Grade discussion", kit.HtmlNow(), StringComparison.Ordinal);

                // The first vote against the grade opens the discussion on the reader's page too.
                await GymSectionGradeTests.As(h, talker).CastAsync(w.BoulderId, 1, "6B", seen: null);
                await CircuitCacheFixture.WaitUntilAsync(() => kit.HtmlNow().Contains("Grade discussion", StringComparison.Ordinal));

                await Discussions(h, talker).PostAsync(w.BoulderId, 1, "The top is far.");
                await CircuitCacheFixture.WaitUntilAsync(() => kit.HtmlNow().Contains("The top is far.", StringComparison.Ordinal));
                Assert.DoesNotContain(talker.DisplayName, kit.HtmlNow(), StringComparison.OrdinalIgnoreCase);
            });
    }

    private static GradeDisputeThreadService Discussions(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GradeDisputeThreadService(h.DbContextFactory, current, NullLogger<GradeDisputeThreadService>.Instance);
    }
}
