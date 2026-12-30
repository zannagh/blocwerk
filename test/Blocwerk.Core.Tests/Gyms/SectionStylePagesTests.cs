// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Styles and hold types on a gym boulder's page and in its add and edit form.</summary>
public sealed class SectionStylePagesTests
{
    private static readonly SectionStyleChoice Dynamic = new(BoulderStyle.Dynamic, BoulderHoldType.None);
    private static readonly SectionStyleChoice Power = new(BoulderStyle.Power, BoulderHoldType.None);
    private static readonly SectionStyleChoice Crimp = new(BoulderStyle.None, BoulderHoldType.Crimp);

    [Fact]
    public async Task TheCard_ShowsTheGymsWord_AndWhatClimbersSay_AndATapJoinsAndLeaves()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await NameAsync(h, w, BoulderStyle.Technical);
        await StyleKit.VoterAsync(h, w, "one", BoulderStyle.Dynamic);
        var climber = await GymKit.AccountAsync(h, "climber");
        await StyleKit.LogAsync(h, w.BoulderId, climber);
        var seen = new List<string>();

        await PageAsync(h, climber, w, async kit =>
        {
            seen.Add(Read(kit));
            await TapAsync(kit, c => c.VoteAsync(Dynamic));
            seen.Add(Read(kit));
            await TapAsync(kit, c => c.VoteAsync(Dynamic));
            seen.Add(Read(kit));
        });

        Assert.Contains(">Gym</h3>", seen[0], StringComparison.Ordinal);
        Assert.Contains("Style</h2>", seen[0], StringComparison.Ordinal);
        Assert.Contains(">Votes</h3>", seen[0], StringComparison.Ordinal);
        Assert.DoesNotContain("Climbers say</h", seen[0], StringComparison.Ordinal);
        Assert.Contains("Technical", seen[0], StringComparison.Ordinal);
        Assert.Contains("aria-pressed=\"false\" aria-label=\"Dynamic, 1 climber\"", seen[0], StringComparison.Ordinal);
        Assert.Contains("aria-pressed=\"true\" aria-label=\"Dynamic, 2 climbers\"", seen[1], StringComparison.Ordinal);
        Assert.Contains("aria-pressed=\"false\" aria-label=\"Dynamic, 1 climber\"", seen[2], StringComparison.Ordinal);
        Assert.Single(await StyleKit.RowsAsync(h));
    }

    [Fact]
    public async Task ThreeAtMost_AndWhatTheGymNamedSince_OrHides_CountsRight()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await StyleKit.VoterAsync(h, w, "climber", BoulderStyle.Dynamic | BoulderStyle.Power, BoulderHoldType.Crimp);
        await NameAsync(h, w, BoulderStyle.Dynamic);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.HiddenStyles, BoulderStyle.Power));
        }

        var seen = new List<string>();
        await PageAsync(h, climber, w, async kit =>
        {
            seen.Add(Read(kit));
            await TapAsync(kit, c => c.VoteAsync(new(BoulderStyle.Funky, BoulderHoldType.None)));
            seen.Add(Read(kit));
            await TapAsync(kit, c => c.VoteAsync(new(BoulderStyle.Reachy, BoulderHoldType.None)));
            await TapAsync(kit, c => c.VoteAsync(Power));
            seen.Add(Read(kit));
        });

        Assert.Contains("aria-pressed=\"true\" aria-label=\"Power\"", seen[0], StringComparison.Ordinal);
        Assert.DoesNotContain("You have picked three", seen[0], StringComparison.Ordinal);
        Assert.Contains("You have picked three", seen[1], StringComparison.Ordinal);
        Assert.DoesNotContain("aria-label=\"Power\"", seen[2], StringComparison.Ordinal);
        Assert.DoesNotContain("What the gym shows", seen[0], StringComparison.Ordinal);
        var row = Assert.Single(await StyleKit.RowsAsync(h));
        Assert.Equal((BoulderStyle.Funky, BoulderHoldType.Crimp), (row.Styles, row.HoldTypes));
    }

    [Fact]
    public async Task WithoutALog_OrOnAnArchivedBoulder_NothingIsATap()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var unlogged = WebUtility.HtmlDecode((await PageAsync(h, climber, w)).Html);
        await StyleKit.VoterAsync(h, w, "one", BoulderStyle.Dynamic);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsArchived, true));
        }

        var archived = WebUtility.HtmlDecode((await PageAsync(h, climber, w)).Html);

        Assert.Contains("Log it, then say what it is like.", unlogged, StringComparison.Ordinal);
        Assert.DoesNotContain("+ Other", unlogged, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Dynamic, 1 climber\"", archived, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-pressed=\"false\" aria-label=\"Dynamic", archived, StringComparison.Ordinal);
        Assert.DoesNotContain("Log it, then", archived, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AModerator_HidesAVotedOne_AndShowsItAgain()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await StyleKit.VoterAsync(h, w, "one", BoulderStyle.None, BoulderHoldType.Crimp);
        var seen = new List<string>();

        await PageAsync(h, w.Moderator, w, async kit =>
        {
            seen.Add(Read(kit));
            await TapAsync(kit, c => c.HideAsync(Crimp));
            seen.Add(Read(kit));
            await TapAsync(kit, c => c.ShowAsync(Crimp));
            seen.Add(Read(kit));
        });

        Assert.Contains("aria-label=\"Hide Crimp\"", seen[0], StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Show Crimp again\"", seen[1], StringComparison.Ordinal);
        Assert.DoesNotContain("Crimp, 1 climber", seen[1], StringComparison.Ordinal);
        Assert.Contains("Crimp, 1 climber", seen[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task HidingASecondOne_KeepsTheFirstHidden_AlsoWhenThePageCouldNotBeReadAgain()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await StyleKit.VoterAsync(h, w, "one", BoulderStyle.Dynamic, BoulderHoldType.Crimp);
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(w.Moderator);
        var read = await new SectionBoulderService(h.DbContextFactory, current, NullLogger<SectionBoulderService>.Instance).GetAsync(w.BoulderId);
        var boulders = Substitute.For<ISectionBoulderService>();
        var broken = false;
        boulders.GetAsync(w.BoulderId, Arg.Any<CancellationToken>()).Returns(_ => broken ? throw new InvalidOperationException("no") : Task.FromResult(read));
        var seen = string.Empty;

        await PageAsync(h, w.Moderator, w, async kit =>
        {
            broken = true;
            await TapAsync(kit, c => c.HideAsync(Crimp));
            seen = Read(kit);
            await TapAsync(kit, c => c.HideAsync(Dynamic));
        }, boulders);

        Assert.Contains("aria-label=\"Show Crimp again\"", seen, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-label=\"Hide Crimp\"", seen, StringComparison.Ordinal);
        await using var db = h.CreateContext();
        var kept = await db.Boulders.IgnoreQueryFilters().SingleAsync(b => b.Id == w.BoulderId);
        Assert.Equal((BoulderStyle.Dynamic, BoulderHoldType.Crimp), (kept.HiddenStyles, kept.HiddenHoldTypes));
    }

    [Fact]
    public async Task DeletingTheOnlyLog_TakesTheVoteOffTheCard()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await StyleKit.VoterAsync(h, w, "climber", BoulderStyle.Dynamic);
        var after = string.Empty;

        await PageAsync(h, climber, w, async kit =>
        {
            var logs = kit.The<SectionBoulderLogs>();
            await logs.DeleteAsync(logs.Listed.Single().Id);
            after = Read(kit);
        });

        Assert.Contains("Log it, then say what it is like.", after, StringComparison.Ordinal);
        Assert.DoesNotContain("Dynamic, 1 climber", after, StringComparison.Ordinal);
        Assert.Contains("You said Dynamic.", after, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatNoChipTakesBack_HasAButton(bool archived)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await StyleKit.VoterAsync(h, w, "climber", BoulderStyle.Dynamic | BoulderStyle.Power);
        await NameAsync(h, w, BoulderStyle.Dynamic);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsArchived, archived));
        }

        var seen = new List<string>();
        await PageAsync(h, climber, w, async kit =>
        {
            seen.Add(Read(kit));
            await TapAsync(kit, c => c.TakeBackAsync());
            seen.Add(Read(kit));
        });

        Assert.Contains(archived ? "You said Dynamic, Power." : "You said Dynamic.", seen[0], StringComparison.Ordinal);
        Assert.DoesNotContain("Take it back", seen[1], StringComparison.Ordinal);
        Assert.Equal(archived ? [] : [BoulderStyle.Power], (await StyleKit.RowsAsync(h)).Select(v => v.Styles));
    }

    [Fact]
    public async Task TheGymsWord_GoesAlongOnlyWhenTouched()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await NameAsync(h, w, BoulderStyle.Technical);
        SectionBoulderInput? untouched = null;
        SectionBoulderInput? touched = null;

        await EditAsync(h, w.Moderator, w, kit =>
        {
            var form = kit.The<SectionBoulderForm>();
            untouched = form.Input();
            form.Tag(BoulderStyle.Technical | BoulderStyle.Power, BoulderHoldType.None);
            touched = form.Input();
            return Task.CompletedTask;
        });

        Assert.Equal((null, null), (untouched!.Styles, untouched.HoldTypes));
        Assert.Equal((BoulderStyle.Technical | BoulderStyle.Power, BoulderHoldType.None), (touched!.Styles, touched.HoldTypes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AClimbersChoice_BecomesAVote_AndAFailedOneLeavesTheBoulderAdded(bool fails)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
        }

        var climber = await GymKit.AccountAsync(h, "climber");
        ISectionStyleService? broken = null;
        if (fails)
        {
            broken = Substitute.For<ISectionStyleService>();
            broken.VoteAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("no"));
        }

        string? error = null;
        var added = 0;
        await GymPageKit.RenderAsync<SectionBoulderAdd>(
            h,
            climber,
            $"gyms/{w.GymId}/sections/{w.SectionId}/add",
            new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId },
            styles: broken,
            whileOpen: async kit =>
            {
                var form = kit.The<SectionBoulderForm>();
                await form.PickColorAsync("red");
                await form.PickGradeAsync("6A");
                form.Tag(BoulderStyle.Dynamic, BoulderHoldType.Crimp);
                var page = kit.The<SectionBoulderAdd>();
                await page.AddAsync();
                (error, added) = (page.Error, page.Added.Count);
                Assert.True(form.Said.IsEmpty);
            });

        Assert.Equal(1, added);
        Assert.Equal(fails ? "Added, but what it is like was not saved. You can say it on its page." : null, error);
        Assert.Equal(fails ? 0 : 1, (await StyleKit.RowsAsync(h)).Count);
    }

    private static string Read(GymPageKit kit) => WebUtility.HtmlDecode(kit.HtmlNow());

    private static Task TapAsync(GymPageKit kit, Func<SectionBoulderStyles, Task> tap) => kit.TapAsync(tap);

    private static async Task NameAsync(WallTestHarness h, SectionWorld w, BoulderStyle styles)
    {
        await using var db = h.CreateContext();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.Styles, styles));
    }

    private static Task<GymPageKit> PageAsync(WallTestHarness h, User who, SectionWorld w, Func<GymPageKit, Task>? whileOpen = null, ISectionBoulderService? boulders = null) =>
        GymPageKit.RenderAsync<SectionBoulderPage>(h, who, $"gyms/{w.GymId}/boulders/{w.BoulderId}", new()
        {
            [nameof(SectionBoulderPage.GymId)] = w.GymId,
            [nameof(SectionBoulderPage.BoulderId)] = w.BoulderId,
        }, whileOpen: whileOpen, boulders: boulders);

    private static Task<GymPageKit> EditAsync(WallTestHarness h, User who, SectionWorld w, Func<GymPageKit, Task> whileOpen) =>
        GymPageKit.RenderAsync<SectionBoulderEdit>(h, who, $"gyms/{w.GymId}/boulders/{w.BoulderId}/edit", new()
        {
            [nameof(SectionBoulderEdit.GymId)] = w.GymId,
            [nameof(SectionBoulderEdit.BoulderId)] = w.BoulderId,
        }, whileOpen: whileOpen);
}
