// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What was typed into the gyms' search before the page was live is searched for while the page still reads its own list.</summary>
public sealed class GymListEarlySearchTests
{
    [Fact]
    public async Task TheAnswerToAnEarlySearch_StaysWhenThePagesOwnListArrives()
    {
        using var h = new WallTestHarness();
        var gyms = Substitute.For<IGymService>();
        EarlyList? page = null;
        gyms.ListAsync(default, default).ReturnsForAnyArgs(new Core.Gyms.GymPage([Gym("Kegelhof")], null));
        gyms.SearchAsync(default, default).ReturnsForAnyArgs([Gym("Blockhaus")]);
        gyms.MineAsync().ReturnsForAnyArgs(async _ =>
        {
            await page!.SearchForAsync("Block");
            return (IReadOnlyList<GymView>)[];
        });

        EarlyList.Made = made => page = made;
        var html = (await GymPageKit.RenderAsync<EarlyList>(h, await GymKit.AccountAsync(h, "reader"), "gyms", gyms: gyms)).Html;

        Assert.Contains("Blockhaus", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Kegelhof", html, StringComparison.Ordinal);
    }

    private static GymView Gym(string name) => new(Guid.NewGuid(), name, GymKind.Gym, "Musterstr. 1, Freiburg", null, null, null, false, false, null);

    /// <summary>The page with something typed into its search.</summary>
    private sealed class EarlyList : GymList
    {
        public EarlyList() => Made?.Invoke(this);

        public static Action<EarlyList>? Made { get; set; }

        public Task SearchForAsync(string name)
        {
            typeof(GymList).GetField("name", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(this, name);
            return SearchAsync();
        }
    }
}
