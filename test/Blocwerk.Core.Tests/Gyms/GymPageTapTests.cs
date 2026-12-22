// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Sessions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Quick taps and slow answers on the gym pages: nothing is added twice, and an old answer never replaces a newer one.</summary>
public sealed class GymPageTapTests
{
    [Fact]
    public async Task ADoubleTap_AddsOneGym()
    {
        using var h = new WallTestHarness();
        var (gyms, creating) = (Substitute.For<IGymService>(), new TaskCompletionSource<GymView>());
        gyms.CreateAsync(default!, default).ReturnsForAnyArgs(_ => creating.Task);
        var page = (await GymPageKit.RenderAsync<GymCreate>(h, await GymKit.AccountAsync(h, "sam"), "gyms/create", gyms: gyms)).The<GymCreate>();

        var first = page.CreateAsync();
        await page.CreateAsync().WaitAsync(TimeSpan.FromSeconds(10));
        creating.SetResult(Gym("Blockhaus"));
        await first;

        await gyms.ReceivedWithAnyArgs(1).CreateAsync(default!, default);
    }

    [Theory]
    [InlineData("Blockhaus", true)]
    [InlineData("Boulderwelt", false)]
    public async Task TheSimilarGyms_CountOnlyForTheNameTheyWereAskedFor(string nameWhenAnswered, bool kept)
    {
        using var h = new WallTestHarness();
        var (gyms, asking) = (Substitute.For<IGymService>(), new TaskCompletionSource<IReadOnlyList<GymView>>());
        gyms.SearchAsync(default, default, default).ReturnsForAnyArgs(_ => asking.Task);
        var page = (await GymPageKit.RenderAsync<GymCreate>(h, await GymKit.AccountAsync(h, "sam"), "gyms/create", gyms: gyms)).The<GymCreate>();
        (page.Name, page.Town) = ("Blockhaus", "Freiburg");

        var check = page.CheckAsync();
        page.Name = nameWhenAnswered;
        asking.SetResult([]);
        await check;

        Assert.Equal(kept, page.Similar is not null);
    }

    [Fact]
    public async Task AnOldSearchAnswer_NeverReplacesTheNewestOne()
    {
        using var h = new WallTestHarness();
        var gyms = Listing();
        var slow = new TaskCompletionSource<IReadOnlyList<GymView>>();
        gyms.SearchAsync("Blo", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(_ => slow.Task);
        gyms.SearchAsync("Blockhaus", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([Gym("Blockhaus")]);
        var page = (await GymPageKit.RenderAsync<GymList>(h, await GymKit.AccountAsync(h, "sam"), "gyms", gyms: gyms)).The<GymList>();

        Field("name").SetValue(page, "Blo");
        var old = page.SearchAsync();
        Field("name").SetValue(page, "Blockhaus");
        await page.SearchAsync();
        slow.SetResult([Gym("Blocschmiede")]);
        await old;

        Assert.Equal(["Blockhaus"], Shown(page));
    }

    [Fact]
    public async Task TwoTapsOnMore_AddThePageOnce_AndASearchMeanwhileDropsIt()
    {
        using var h = new WallTestHarness();
        var gyms = Listing();
        var more = new TaskCompletionSource<Blocwerk.Core.Gyms.GymPage>();
        gyms.ListAsync(Arg.Is(1), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(_ => more.Task);
        gyms.SearchAsync("Kegel", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([Gym("Kegelhof")]);
        var sam = await GymKit.AccountAsync(h, "sam");
        var page = (await GymPageKit.RenderAsync<GymList>(h, sam, "gyms", gyms: gyms)).The<GymList>();

        var first = page.MoreAsync();
        await page.MoreAsync().WaitAsync(TimeSpan.FromSeconds(10));
        more.SetResult(new([Gym("Second")], 2));
        await first;
        Assert.Equal(["First", "Second"], Shown(page));

        more = new TaskCompletionSource<Blocwerk.Core.Gyms.GymPage>();
        page = (await GymPageKit.RenderAsync<GymList>(h, sam, "gyms", gyms: gyms)).The<GymList>();
        first = page.MoreAsync();
        Field("name").SetValue(page, "Kegel");
        await page.SearchAsync();
        more.SetResult(new([Gym("Second")], 2));
        await first;
        Assert.Equal(["Kegelhof"], Shown(page));
    }

    [Fact]
    public async Task AFailedSave_IsSaidOnThePage_WhichStaysOpen()
    {
        using var h = new WallTestHarness();
        var ascents = Substitute.For<IGymAscentService>();
        ascents.ListMineAsync(default, default, default).ReturnsForAnyArgs(new GymAscentPage([], null));
        ascents.LogAsync(default, default!, default, default, default, default).ReturnsForAnyArgs<Blocwerk.Core.Entities.GymAscent>(_ => throw new TimeoutException());
        var logger = (await GymPageKit.RenderAsync<GradeLogger>(
            h, await GymKit.AccountAsync(h, "sam"), "gyms/1", new() { [nameof(GradeLogger.GymId)] = Guid.NewGuid() }, ascents: ascents)).The<GradeLogger>();
        var error = typeof(GradeLogger).GetField("error", BindingFlags.Instance | BindingFlags.NonPublic)!;

        await logger.LogAsync(new GradeTick("6B", AttemptType.Send));

        Assert.Equal("That was not saved. Please try again.", error.GetValue(logger));
    }

    // One page of the list, with a second one to ask for.
    private static IGymService Listing()
    {
        var gyms = Substitute.For<IGymService>();
        gyms.MineAsync(default).ReturnsForAnyArgs([]);
        gyms.ListAsync(Arg.Is(0), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new Blocwerk.Core.Gyms.GymPage([Gym("First")], 1));
        return gyms;
    }

    private static GymView Gym(string name) => new(Guid.NewGuid(), name, GymKind.Gym, "Musterstr. 1, Freiburg", null, null, null, false, false, null);

    private static FieldInfo Field(string name) => typeof(GymList).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static IEnumerable<string> Shown(GymList page) => ((List<GymView>)Field("gyms").GetValue(page)!).Select(g => g.Name);
}
