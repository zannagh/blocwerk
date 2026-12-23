// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.LookOver;
using Blocwerk.Web.Components.Shared.LookOver;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>The wall page's notice while nobody has checked the holds a new wall's first scan put on it.</summary>
public sealed class UncheckedHoldsBannerTests
{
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

    [Fact]
    public async Task AnyOtherUpdate_KeepsItsWords()
    {
        var html = await RenderAsync(State(3, canLookOver: true, holds: null));

        Assert.Contains("3 findings are waiting for a look-over.", html);
        Assert.DoesNotContain("Check the holds", html);
    }

    private static WallLookOverState State(int open, bool canLookOver, int? holds) =>
        new(true, DateTimeOffset.UtcNow, 1, open, open, null, null, canLookOver, UncheckedHolds: holds);

    private static async Task<string> RenderAsync(WallLookOverState state)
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
                [nameof(WallLookOverBanner.OnCheckHolds)] = EventCallback.Factory.Create(new object(), () => { }),
            });
            return (await renderer.RenderComponentAsync<WallLookOverBanner>(parameters)).ToHtmlString();
        });
    }
}
