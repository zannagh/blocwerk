// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The live page of a section's boulder, following the server's finished HTML.</summary>
public sealed class SectionBoulderGoingLiveTests
{
    private static readonly TimeSpan PastTheHold = TimeSpan.FromSeconds(3);

    [Fact]
    public async Task ACardThatDoesNotAnswer_DoesNotHoldTheBoulderBack()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var reader = await GymKit.AccountAsync(h, "reader");
        var never = new TaskCompletionSource<(List<BoulderComment> Items, int TotalCount)>();
        var comments = Substitute.For<ICommentService>();
        comments.GetCommentsAsync(default).ReturnsForAnyArgs(never.Task);
        var state = await FollowingAsync(reader.Id, w.BoulderId);

        await GymPageKit.RenderAsync<SectionBoulderPage>(
            h,
            reader,
            $"gyms/{w.GymId}/boulders/{w.BoulderId}",
            new() { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId },
            more: x => x.AddSingleton(state.State).AddSingleton(state.Names).AddSingleton(comments),
            settled: false,
            whileOpen: async kit =>
            {
                await Task.Delay(PastTheHold);
                var html = kit.HtmlNow();
                Assert.DoesNotContain("Loading...", html, StringComparison.Ordinal);
                Assert.Contains("data-bw-action=\"attempt\"", html, StringComparison.Ordinal);
                never.SetResult(([], 0));
            });
    }

    [Fact]
    public async Task ADiscussionReadLate_DoesNotComeBackOverANewMessage()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (talker, reader) = (await GymKit.AccountAsync(h, "talker"), await GymKit.AccountAsync(h, "reader"));
        await DisputeAsync(h, w, talker);
        var real = Discussions(h, reader);
        var slow = true;
        var talks = Substitute.For<IGradeDisputeThreadService>();
        talks.GetAsync(default, default).ReturnsForAnyArgs(async call =>
        {
            var found = await real.GetAsync(call.ArgAt<Guid>(0), call.ArgAt<int>(1), call.ArgAt<bool>(2));
            if (slow)
            {
                slow = false;
                await Task.Delay(PastTheHold);
            }

            return found;
        });
        var state = await FollowingAsync(reader.Id, w.BoulderId);

        await GymPageKit.RenderAsync<SectionBoulderPage>(
            h,
            reader,
            $"gyms/{w.GymId}/boulders/{w.BoulderId}",
            new() { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId },
            more: x => x.AddSingleton(state.State).AddSingleton(state.Names).AddSingleton(talks),
            whileOpen: async kit =>
            {
                // The page has drawn; the first read of the discussion is in by now.
                await Task.Delay(PastTheHold);
                await Discussions(h, talker).PostAsync(w.BoulderId, 1, "The top is far.");
                await kit.The<SectionBoulderPage>().OnOfflineQueueFlushed();
                await CircuitCacheFixture.WaitUntilAsync(() => kit.HtmlNow().Contains("The top is far.", StringComparison.Ordinal));
            });
    }

    // What the server's render left in the page, as the circuit is given it.
    private static async Task<(PersistentComponentState State, SectionNames Names)> FollowingAsync(Guid readerId, Guid boulderId)
    {
        var handoff = new SectionNameHandoff();
        var ticket = new SectionNames(handoff: handoff).HandOff(readerId, boulderId);
        var store = Substitute.For<IPersistentComponentStateStore>();
        store.GetPersistedStateAsync().Returns(Task.FromResult<IDictionary<string, byte[]>>(
            new Dictionary<string, byte[]> { ["section-boulder-names"] = JsonSerializer.SerializeToUtf8Bytes(ticket) }));
        var manager = new ComponentStatePersistenceManager(NullLogger<ComponentStatePersistenceManager>.Instance);
        await manager.RestoreStateAsync(store);
        return (manager.State, new SectionNames(handoff: handoff));
    }

    // A grade somebody who climbed it votes against: that opens the discussion.
    private static async Task DisputeAsync(WallTestHarness h, SectionWorld w, User talker)
    {
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == w.BoulderId)
                .ExecuteUpdateAsync(x => x.SetProperty(b => b.Grade, "6A").SetProperty(b => b.CreatedByUserId, w.Owner.Id));
        }

        await new ClimberKit(h, talker).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await GymSectionGradeTests.As(h, talker).CastAsync(w.BoulderId, 1, "6B", seen: null);
    }

    private static GradeDisputeThreadService Discussions(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GradeDisputeThreadService(h.DbContextFactory, current, NullLogger<GradeDisputeThreadService>.Instance);
    }
}
