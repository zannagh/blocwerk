// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The live boulder page draws nothing before it has read everything, so the server's finished page stays until then.</summary>
public sealed class BoulderPageFirstDrawingTests
{
    private const string Loading = "Loading...";
    private readonly TaskCompletionSource<RatingInfo> rating = new();
    private readonly IGradeVoteService votes = Substitute.For<IGradeVoteService>();
    private readonly IBoulderFeedbackService feedback = Substitute.For<IBoulderFeedbackService>();
    private readonly ICommentService comments = Substitute.For<ICommentService>();

    [Fact]
    public async Task NothingIsDrawn_UntilEverythingIsRead_ThenTheWholePageWithItsVotes()
    {
        await using var page = await OpenAsync();

        Assert.Equal(string.Empty, await page.HtmlAsync());

        rating.SetResult(new RatingInfo(null, 0, null));
        await page.Root.QuiescenceTask;
        var html = await page.HtmlAsync();
        Assert.Contains(page.Name, html, StringComparison.Ordinal);
        Assert.Contains("vote-ask", html, StringComparison.Ordinal);
        await votes.Received(1).GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASlowRead_SaysLoading_AndNeverShowsHalfOfThePage()
    {
        await using var page = await OpenAsync();

        await Task.Delay(TimeSpan.FromSeconds(3));
        var waiting = await page.HtmlAsync();
        Assert.Contains(Loading, waiting, StringComparison.Ordinal);
        Assert.DoesNotContain(page.Name, waiting, StringComparison.Ordinal);

        rating.SetResult(new RatingInfo(null, 0, null));
        await page.Root.QuiescenceTask;
        Assert.Contains(page.Name, await page.HtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task VotesThatNeverAnswer_DoNotHoldUpThePage()
    {
        await using var page = await OpenAsync(hangingVotes: true);
        rating.SetResult(new RatingInfo(null, 0, null));

        await Task.Delay(TimeSpan.FromSeconds(3));

        var html = await page.HtmlAsync();
        Assert.Contains(page.Name, html, StringComparison.Ordinal);
        Assert.DoesNotContain(Loading, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheComments_AreInTheFirstDrawing_AndLookTheSameOnceTheListHasReadForItself()
    {
        await using var page = await OpenAsync();
        var author = new User { Id = Guid.NewGuid(), Identifier = "nadia", DisplayName = "Nadia", AvatarImage = [1] };
        var read = (new List<BoulderComment> { new() { Id = Guid.NewGuid(), User = author, UserId = author.Id, Text = "Left foot first" } }, 12);
        var again = new TaskCompletionSource<(List<BoulderComment> Items, int TotalCount)>();
        comments.GetCommentsAsync(default).ReturnsForAnyArgs(Task.FromResult(read), again.Task);
        rating.SetResult(new RatingInfo(null, 0, null));

        var first = await CommentsAsync(page, html => html.Contains("Left foot first", StringComparison.Ordinal));
        Assert.Contains("Nadia", first, StringComparison.Ordinal);
        Assert.Contains("Load more", first, StringComparison.Ordinal);

        again.SetResult(read);
        await page.Root.QuiescenceTask;
        Assert.Equal(first, await CommentsAsync(page, _ => true));
        await comments.ReceivedWithAnyArgs(2).GetCommentsAsync(default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AListMadeAnew_DoesNotShowWhatWasDeletedMeanwhile(bool hiddenAtFirst)
    {
        const string update = "This wall is currently being updated";
        var author = new User { Id = Guid.NewGuid(), Identifier = "nadia", DisplayName = "Nadia" };
        var old = new List<BoulderComment> { new() { Id = Guid.NewGuid(), User = author, UserId = author.Id, Text = "Deleted since" } };
        await using var page = await LiveBoulderPage.OpenAsync(p =>
        {
            p.Updating = hiddenAtFirst;
            p.Comments.GetCommentsAsync(default).ReturnsForAnyArgs((old, 1));
        });
        Assert.Contains(hiddenAtFirst ? update : "Deleted since", await page.HtmlAsync(), StringComparison.Ordinal);
        page.Updating = true;
        page.Changed();
        await page.UntilAsync(html => html.Contains(update, StringComparison.Ordinal));
        var again = new TaskCompletionSource<(List<BoulderComment> Items, int TotalCount)>();
        page.Comments.GetCommentsAsync(default).ReturnsForAnyArgs(again.Task);

        page.Updating = false;
        page.Changed();
        var html = await page.UntilAsync(html => html.Contains("comments-section", StringComparison.Ordinal));

        Assert.DoesNotContain("Deleted since", html, StringComparison.Ordinal);
        again.SetResult(([], 0));
        await page.UntilAsync(shown => shown.Contains("No comments yet.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CommentsThatNeverAnswer_DoNotHoldUpThePage()
    {
        await using var page = await OpenAsync();
        comments.GetCommentsAsync(default).ReturnsForAnyArgs(new TaskCompletionSource<(List<BoulderComment> Items, int TotalCount)>().Task);
        rating.SetResult(new RatingInfo(null, 0, null));

        await Task.Delay(TimeSpan.FromSeconds(3));

        Assert.Contains(page.Name, await page.HtmlAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(3000)]
    public async Task AnotherBoulderOnTheSamePage_DoesNotWaitForTheFirst(int after)
    {
        await using var page = await OpenAsync();
        var next = await page.World.BoulderAsync(b => b.Name = "The next one");
        feedback.GetRatingAsync(next).Returns(new RatingInfo(null, 0, null));
        await Task.Delay(after);

        await page.Renderer.Dispatcher.InvokeAsync(() => page.Shown.GoTo(next));
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Contains("The next one", await page.HtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedRead_IsThePagesError_AsAlways()
    {
        await using var page = await OpenAsync();

        rating.SetException(new TimeoutException("no answer"));

        await Assert.ThrowsAsync<TimeoutException>(() => page.Root.QuiescenceTask);
    }

    [Fact]
    public async Task AfterAnotherBoulder_ThePageDrawsAtOnce_SoThatTheOldOneIsGone()
    {
        await using var page = await OpenAsync(afterAnother: true);

        // "Loading...", or already this boulder when it came from the cache: either takes the old one off the screen.
        Assert.NotEqual(string.Empty, await page.HtmlAsync());
        rating.SetResult(new RatingInfo(null, 0, null));
        await page.Root.QuiescenceTask;
        Assert.Contains(page.Name, await page.HtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTurn_IsOver_WithTheStepThatLeftThePage()
    {
        var turn = new BoulderPageTurn();

        // On a dispatcher, as in the page: one step at a time.
        await Dispatcher.CreateDefault().InvokeAsync(async () =>
        {
            var leaving = turn.LeaveAsync();
            Assert.True(turn.LeftJustNow);

            await leaving;
            Assert.False(turn.LeftJustNow);
        });
    }

    // The part of the page with the comments, once the page is as asked for.
    private static async Task<string> CommentsAsync(Page page, Func<string, bool> shown)
    {
        var html = await page.HtmlAsync();
        for (var i = 0; i < 250 && !shown(html); i++)
        {
            await Task.Delay(20);
            html = await page.HtmlAsync();
        }

        Assert.True(shown(html), "The page never showed it.");
        var start = html.IndexOf("comments-section", StringComparison.Ordinal);
        return html[start..html.IndexOf("beta-section", start, StringComparison.Ordinal)];
    }

    private async Task<Page> OpenAsync(bool afterAnother = false, bool hangingVotes = false)
    {
        var w = await VisitorContentWorld.CreateAsync();
        feedback.GetRatingAsync(default).ReturnsForAnyArgs(rating.Task);
        votes.GetAsync(default, default).ReturnsForAnyArgs(
            hangingVotes
                ? new TaskCompletionSource<IReadOnlyList<GradeVoteBlock>>().Task
                : Task.FromResult<IReadOnlyList<GradeVoteBlock>>(
                    [new GradeVoteBlock(1, "6A", "6A", false, [], null, null, null, null, CanVote: true, CanDecide: false)]));
        comments.GetCommentsAsync(default).ReturnsForAnyArgs((new List<BoulderComment>(), 0));
        var styles = Substitute.For<IWallStyleService>();
        styles.GetCatalogAsync(default).ReturnsForAnyArgs(BoulderStyleCatalog.BuiltIn);
        var given = GuestPageRenderTests.Given(w, w.Harness.CurrentUser).AddSingleton(feedback).AddSingleton(votes).AddSingleton(comments)
            .AddSingleton<IBoulderService>(w.Harness.BoulderService).AddSingleton<IWallService>(w.Harness.WallService)
            .AddSingleton<IAttemptService>(w.Harness.AttemptService).AddSingleton(styles)
            .AddSingleton(w.Harness.WallHoldTypes).AddSingleton(w.Harness.BetaVideoService);
        var services = new GuestPageServices(given.BuildServiceProvider());
        var renderer = new InteractiveHtmlRenderer(services);
        KeptBoulderPage? kept = null;
        var root = await renderer.Dispatcher.InvokeAsync(() =>
        {
            if (afterAnother)
            {
                _ = ((BoulderPageTurn)services.GetService(typeof(BoulderPageTurn))!).LeaveAsync();
            }

            var route = GuestPageRenderTests.Route(w, w.BoulderId);
            route[nameof(KeptBoulderPage.Made)] = (Action<KeptBoulderPage>)(made => kept = made);
            return renderer.BeginRenderingComponent(typeof(KeptBoulderPage), ParameterView.FromDictionary(route));
        });
        await using var db = w.Harness.CreateContext();
        return new Page(w, renderer, root, kept!, (await db.Boulders.FindAsync(w.BoulderId))!.Name);
    }

    private sealed record Page(VisitorContentWorld World, InteractiveHtmlRenderer Renderer, HtmlRootComponent Root, KeptBoulderPage Shown, string Name) : IAsyncDisposable
    {
        public Task<string> HtmlAsync() => Renderer.Dispatcher.InvokeAsync(Root.ToHtmlString);

        public async ValueTask DisposeAsync()
        {
            await Renderer.DisposeAsync();
            World.Dispose();
        }
    }
}
