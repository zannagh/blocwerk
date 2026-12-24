// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared.LookOver;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>The wall page's notice while nobody has checked the holds a new wall's first scan put on it.</summary>
public sealed class UncheckedHoldsBannerTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly WallUncheckedModel Model = new(32, 1, 3.2, [new ClampedSurface("Side", -8, 0)], CanStartAgain: true);

    [Theory]
    [InlineData(0, "All checked", "Finish the look-over")]
    [InlineData(2, "For 2 more questions, look over the wall.", "All checked")]
    public async Task WhoMayEdit_IsToldToDeleteWhatIsNoHold_AndGetsTheWayThere(int open, string shown, string notShown)
    {
        var html = await RenderAsync(State(open, canLookOver: true, holds: 214));

        Assert.Contains("214 holds found, nobody has checked them yet.", html);
        Assert.Contains("Delete what is not a hold", html);
        Assert.Contains("Check the holds", html);
        Assert.Contains(shown, html);
        Assert.DoesNotContain(notShown, html);
    }

    [Fact]
    public async Task AMember_IsToldThatSomeMayBeWrong_WithoutAButton()
    {
        var html = await RenderAsync(State(0, canLookOver: false, holds: 214));

        Assert.Contains("nobody has checked them yet", html);
        Assert.Contains("Some may not be real holds.", html);
        Assert.DoesNotContain("btn-secondary", html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AModelNobodyChecked_IsOneLine_WithTheRestFolded_AndTheWayToStartAgain_WhileThatIsPossible(bool canStartAgain)
    {
        var html = await RenderAsync(State(0, canLookOver: true, holds: 214) with { UncheckedModel = Model with { CanStartAgain = canStartAgain } });

        Assert.Contains("The 3D model is not checked either. Measured angle: 32&#xB0;.</span>", html);
        var folded = html[html.IndexOf("<details", StringComparison.Ordinal)..html.IndexOf("</details>", StringComparison.Ordinal)];
        Assert.Contains("More about the model</summary>", folded);
        Assert.Contains("Side is a slab", folded);
        Assert.Equal(canStartAgain, folded.Contains("Wrong shape?", StringComparison.Ordinal));
        Assert.Equal(canStartAgain, html.Contains("Start this wall again</button>", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StartingAgain_IsNotAdvised_WhereItsButtonIsMissing()
    {
        var html = await RenderAsync(State(0, canLookOver: true, holds: 214) with { UncheckedModel = Model }, startAgain: false);

        Assert.Contains("More about the model", html);
        Assert.DoesNotContain("start this wall again", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WhileTheHoldsAreEdited_NothingIsSaidAboutTheModel()
    {
        var html = await RenderAsync(State(0, canLookOver: true, holds: 214) with { UncheckedModel = Model }, startAgain: false, checkHolds: false);

        Assert.Contains("Delete what is not a hold", html);
        Assert.DoesNotContain("model", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheReviewsLine_NamesTheAngle() =>
        Assert.Equal("Nobody has checked this wall's 3D model. Measured angle: 32°.", LookOverCopy.UncheckedModelInReview(Model));

    [Fact]
    public void OnAShortPhone_ItIsOneLine() =>
        Assert.Equal("3D model not checked, 32°", LookOverCopy.UncheckedModelShort(Model));

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(0, 1, true)]
    public void TheReview_HasMoreToTell_OnlyWhenTheScanDecidedMoreThanTheAngle(int plain, int clamped, bool more) =>
        Assert.Equal(more, LookOverCopy.HasModelFacts(new WallUncheckedModel(32, plain, plain * 3.2, Model.ClampedSurfaces.Take(clamped).ToList(), CanStartAgain: true)));

    [Fact]
    public void TheModelsFacts_AreALineEach() =>
        Assert.Equal(
            [
                "1 plain area beside the climbing wall was left out (3.2\u00A0m²).",
                "Side is a slab, 8° off vertical. Slab angles cannot be set, so it counts as vertical.",
                "Wrong angle? Change it in the settings.",
                "Wrong shape? Start this wall again before anybody sets a boulder.",
            ],
            LookOverCopy.UncheckedModelFacts(Model, startAgainOffered: true));

    [Fact]
    public void TheModelsFacts_CountSeveralPlainAreas_AndNameARoof() =>
        Assert.Equal(
            [
                "2 plain areas beside the climbing wall were left out (4.0\u00A0m² in all).",
                "Top leans past a flat roof, so it counts as a roof (90°).",
                "Wrong angle? Change it in the settings.",
            ],
            LookOverCopy.UncheckedModelFacts(new WallUncheckedModel(0, 2, 4.0, [new ClampedSurface("Top", 95, 90)], CanStartAgain: false), startAgainOffered: false));

    [Fact]
    public void TheModelsFacts_WithNothingLeftOut_OnlySayWhereToChangeAnAngle() =>
        Assert.Equal(
            ["Wrong angle? Change it in the settings."],
            LookOverCopy.UncheckedModelFacts(new WallUncheckedModel(0, 0, 0, [], CanStartAgain: false), startAgainOffered: false));

    [Fact]
    public async Task ARefusedAllChecked_SaysWhy_AndShowsTheNewNumbers()
    {
        var lookOver = Substitute.For<IWallLookOverService>();
        lookOver.FinishAsync(default, default, default).ThrowsAsyncForAnyArgs(new UserFacingException("1 findings are still open."));
        lookOver.GetStateAsync(default, default).ReturnsForAnyArgs(State(1, canLookOver: true, holds: 214));
        var banner = new WallLookOverBanner();
        typeof(WallLookOverBanner).GetProperty("LookOver", Hidden)!.SetValue(banner, lookOver);
        typeof(WallLookOverBanner).GetField("state", Hidden)!.SetValue(banner, State(0, canLookOver: true, holds: 214));

        await (Task)typeof(WallLookOverBanner).GetMethod("FinishAsync", Hidden)!.Invoke(banner, null)!;

        Assert.Equal("1 findings are still open.", typeof(WallLookOverBanner).GetField("error", Hidden)!.GetValue(banner));
        Assert.Equal(1, ((WallLookOverState)typeof(WallLookOverBanner).GetField("state", Hidden)!.GetValue(banner)!).OpenFindings);
    }

    [Fact]
    public async Task AnyOtherUpdate_KeepsItsWords()
    {
        var html = await RenderAsync(State(3, canLookOver: true, holds: null));

        Assert.Contains("3 findings are waiting for a look-over.", html);
        Assert.DoesNotContain("Check the holds", html);
    }

    private static WallLookOverState State(int open, bool canLookOver, int? holds) =>
        new(true, DateTimeOffset.UtcNow, 1, open, open, null, null, canLookOver, UncheckedHolds: holds);

    private static async Task<string> RenderAsync(WallLookOverState state, bool startAgain = true, bool checkHolds = true)
    {
        var lookOver = Substitute.For<IWallLookOverService>();
        lookOver.GetStateAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(state);
        await using var services = new ServiceCollection().AddLogging().AddSingleton(lookOver).AddSingleton(Substitute.For<IKioskContext>()).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(WallLookOverBanner.WallId)] = Guid.NewGuid(),
                [nameof(WallLookOverBanner.OnCheckHolds)] = checkHolds ? EventCallback.Factory.Create(new object(), () => { }) : default,
                [nameof(WallLookOverBanner.OnStartAgain)] = startAgain ? EventCallback.Factory.Create(new object(), () => { }) : default,
            });
            return (await renderer.RenderComponentAsync<WallLookOverBanner>(parameters)).ToHtmlString();
        });
    }
}
