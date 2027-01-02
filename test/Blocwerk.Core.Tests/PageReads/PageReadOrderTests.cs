// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Runtime.CompilerServices;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Live;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.PageReads;

/// <summary>
/// What the wall page and the boulder page ask their services, in which order and how often: at their first drawing and
/// when somebody else changes the wall (there without the order), for each kind of viewer. The expected calls are in
/// <c>Expected/</c>; run with <c>BW_PAGE_READS=write</c> to write them anew after an intended change.
/// </summary>
public sealed class PageReadOrderTests
{
    private const string Feed = "IWallFeed.";

    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(50);

    // The live lists gather their reloads for a while before they read, so a page is quiet only well after that.
    private static readonly TimeSpan Quiet = LeafFeed.ReloadDelay * 3;

    [Theory]
    [InlineData("owner")]
    [InlineData("member")]
    [InlineData("guest-role")]
    [InlineData("visitor")]
    [InlineData("share-member")]
    [InlineData("share-visitor")]
    [InlineData("kiosk")]
    public Task TheBoulderPage_AsksTheSameInTheSameOrder(string viewer) => CompareAsync<BoulderDetail>("boulder", viewer);

    [Theory]
    [InlineData("owner")]
    [InlineData("member")]
    [InlineData("guest-role")]
    [InlineData("visitor")]
    [InlineData("share-member")]
    [InlineData("share-visitor")]
    [InlineData("kiosk")]
    public Task TheWallPage_AsksTheSameInTheSameOrder(string viewer) => CompareAsync<WallDetail>("wall", viewer);

    // The boulder page waits a while for its cards before the first drawing. A busy machine runs past that, and the cards
    // then read for themselves, in another order: the hold is on a clock here that never runs out.
    [Fact]
    public Task TheBoulderPage_AsksInTheSameOrder_HoweverLongAReadTakes() =>
        CompareAsync<BoulderDetail>("boulder", "share-member", slowVotes: true);

    private static async Task CompareAsync<TPage>(string page, string viewer, bool slowVotes = false)
        where TPage : Microsoft.AspNetCore.Components.IComponent
    {
        using var w = await PageReadWorld.CreateAsync();
        var log = new CallLog();
        var services = w.Services(Viewer(w, viewer), log, viewer == "kiosk" ? Kiosk(w) : null, add: services =>
        {
            services.AddSingleton<TimeProvider>(new NeverRunsOut());
            if (slowVotes)
            {
                AddSlowVotes(services, w, viewer);
            }
        });
        var route = w.Route(page == "boulder", viewer.StartsWith("share", StringComparison.Ordinal));
        await using var renderer = new InteractiveHtmlRenderer(services);

        await renderer.RenderLiveAsync<TPage>(route);
        var first = await SettledAsync(log);
        var cache = (WallCacheState)services.GetService(typeof(WallCacheState))!;
        typeof(WallCacheState).GetMethod("OnViewerChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(cache, [w.World.Harness.WallId]);
        // The cards read again each on their own, in no fixed order: what counts is which reads, and how many of each.
        var changed = await SettledAsync(log);

        var actual = Recorded(first, changed);
        var file = Path.Combine(Folder(), $"{page}-{viewer}.txt");
        if (Environment.GetEnvironmentVariable("BW_PAGE_READS") == "write")
        {
            await File.WriteAllTextAsync(file, actual);
        }

        Assert.Equal((await File.ReadAllTextAsync(file)).ReplaceLineEndings("\n"), actual);
    }

    // The live feed's subscriptions run beside the page's loads and land anywhere among them, on a busy machine also after the
    // first drawing has settled: they are counted once for the whole run.
    private static string Recorded(List<string> first, List<string> changed)
    {
        static bool IsFeed(string call) => call.StartsWith(Feed, StringComparison.Ordinal);
        var feed = first.Concat(changed).Count(IsFeed);
        var after = changed.Where(c => !IsFeed(c)).Order(StringComparer.Ordinal);
        string[] lines = ["# first drawing", .. first.Where(c => !IsFeed(c)), "# wall changed", .. after, $"# live feed calls: {feed}"];
        return string.Join('\n', lines) + "\n";
    }

    // The calls until the page has been quiet for a moment.
    private static async Task<List<string>> SettledAsync(CallLog log)
    {
        var calls = new List<string>();
        var quiet = TimeSpan.Zero;
        while (quiet < Quiet)
        {
            await Task.Delay(Look);
            var more = log.Take();
            calls.AddRange(more);
            quiet = more.Count == 0 ? quiet + Look : TimeSpan.Zero;
        }

        return calls;
    }

    // The first card's read takes longer than the page's hold.
    private static void AddSlowVotes(IServiceCollection services, PageReadWorld w, string viewer)
    {
        var real = new GradeVoteService(w.World.Harness.DbContextFactory, Viewer(w, viewer), NullLogger.Instance);
        var slow = Substitute.For<IGradeVoteService>();
        slow.GetAsync(default).ReturnsForAnyArgs(call =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(2.5));
            return real.GetAsync(call.Arg<Guid>());
        });
        services.AddSingleton(slow);
    }

    private static ICurrentUserService Viewer(PageReadWorld w, string viewer)
    {
        if (viewer is "visitor" or "share-visitor" or "kiosk")
        {
            return VisitorContentWorld.Nobody();
        }

        var user = viewer == "owner" ? w.World.Harness.Owner : viewer == "guest-role" ? w.Guest : w.Member;
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(user);
        return current;
    }

    private static IKioskContext Kiosk(PageReadWorld w)
    {
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(w.World.Harness.WallId);
        kiosk.KioskApiKeyId.Returns(Guid.NewGuid());
        return kiosk;
    }

    // Timers that never fire: the page's hold lasts as long as its reads do.
    private sealed class NeverRunsOut : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Idle();

        private sealed class Idle : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Expected");
}
