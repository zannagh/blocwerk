// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Sessions;
using Microsoft.AspNetCore.Components;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>"Start session": the walls somebody is on and the gyms they climb in, and what a pick starts.</summary>
public sealed class StartSessionSheetTests
{
    private const string InGyms = "Gyms you climb in";
    private const string ByGrade = ">Log by grade</button>";
    private const string FindAGym = ">Find a gym</a>";

    [Fact]
    public async Task WallsAndGyms_AreBothOffered()
    {
        using var h = new WallTestHarness();
        var (sam, _) = await ClimberAsync(h);

        var html = (await OpenAsync(h, sam, WallsOf("Attic"))).Html;

        Assert.Contains("Where are you climbing?", html);
        Assert.Contains("Attic", html);
        Assert.Contains(InGyms, html);
        Assert.Contains("Blockhaus", html);
        Assert.Contains("href=\"/gyms\"", html);
        Assert.DoesNotContain(FindAGym, html);
        Assert.DoesNotContain(ByGrade, html);
    }

    [Fact]
    public async Task SomebodyNew_FindsAGym_OrLogsByGrade()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        await GymKit.GymAsync(h);

        var html = (await OpenAsync(h, sam, WallsOf())).Html;

        Assert.Contains("not a member of any wall yet.", html);
        Assert.Contains(FindAGym, html);
        Assert.Contains(ByGrade, html);
        Assert.DoesNotContain(InGyms, html);
    }

    [Fact]
    public async Task OnAWallTablet_ThereAreWallsOnly_AndTheGymsAreNotRead()
    {
        using var h = new WallTestHarness();
        var (sam, _) = await ClimberAsync(h);
        var (kiosk, gyms) = (Substitute.For<IKioskContext>(), Substitute.For<IGymService>());
        kiosk.IsKiosk.Returns(true);

        var html = (await OpenAsync(h, sam, WallsOf("Attic"), gyms: gyms, kiosk: kiosk)).Html;

        Assert.Contains("Which wall are you on?", html);
        Assert.Contains("Attic", html);
        Assert.DoesNotContain("/gyms", html);
        await gyms.DidNotReceiveWithAnyArgs().ClimbedInAsync(default, default);
    }

    [Fact]
    public async Task WhenTheGymsCannotBeRead_TheWallsAreStillThere()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var gyms = Substitute.For<IGymService>();
        gyms.ClimbedInAsync(default, default).ReturnsForAnyArgs<IReadOnlyList<GymView>>(_ => throw new TimeoutException());

        var html = (await OpenAsync(h, sam, WallsOf("Attic"), gyms: gyms)).Html;

        Assert.Contains("Attic", html);
        Assert.Contains(FindAGym, html);
    }

    [Fact]
    public async Task PickingAGym_StartsThere_AndOpensItsPage()
    {
        using var h = new WallTestHarness();
        var (sam, gymId) = await ClimberAsync(h);

        var kit = await OpenAsync(h, sam, WallsOf(), kit => kit.TapAsync<StartSessionSheet>(s => s.StartInGymAsync(gymId)));

        Assert.EndsWith($"/gyms/{gymId}", kit.Navigation.Uri);
        Assert.Equal(gymId, (await GymKit.SessionsAs(h, sam).GetActiveSessionAsync())!.GymId);
    }

    [Fact]
    public async Task ASessionBegunMeanwhile_IsNamedFirst_AndEndedByTheNextPick()
    {
        using var h = new WallTestHarness();
        var (sam, gymId) = await ClimberAsync(h);
        var (other, _) = await GymKit.GymAsync(h, "Kegelhof");

        await OpenAsync(h, sam, WallsOf(), async kit =>
        {
            await GymKit.SessionsAs(h, sam).StartGymSessionAsync(other);
            await kit.TapAsync<StartSessionSheet>(s => s.StartInGymAsync(gymId));
            Assert.Contains("nothing was started", kit.HtmlNow());
            Assert.Contains("in a session at Kegelhof. A new session ends it.", kit.HtmlNow());
            Assert.Equal(other, (await GymKit.SessionsAs(h, sam).GetActiveSessionAsync())!.GymId);

            await kit.TapAsync<StartSessionSheet>(s => s.StartInGymAsync(gymId));
        });

        Assert.Equal(gymId, (await GymKit.SessionsAs(h, sam).GetActiveSessionAsync())!.GymId);
    }

    [Fact]
    public async Task AGymThatWasHiddenMeanwhile_StartsNothing_AndSaysSo()
    {
        using var h = new WallTestHarness();
        var (sam, gymId) = await ClimberAsync(h);

        await OpenAsync(h, sam, WallsOf("Attic"), async kit =>
        {
            await GymKit.HideAsync(h, gymId);
            await kit.TapAsync<StartSessionSheet>(s => s.StartInGymAsync(gymId));
            Assert.Contains("The session was not started. Please try again.", kit.HtmlNow());
        });

        Assert.Null(await GymKit.SessionsAs(h, sam).GetActiveSessionAsync());
    }

    [Fact]
    public async Task WhileAStartIsOnItsWay_TheSheetCannotBeClosed()
    {
        using var h = new WallTestHarness();
        var (sam, gymId) = await ClimberAsync(h);
        var closed = 0;
        var parameters = new Dictionary<string, object?>
        {
            [nameof(StartSessionSheet.OnClose)] = EventCallback.Factory.Create(this, () => closed++),
        };

        await OpenAsync(h, sam, WallsOf(), async kit =>
        {
            await kit.TapAsync<StartSessionSheet>(s => s.CloseAsync());
            Assert.Equal(1, closed);
            await kit.TapAsync<StartSessionSheet>(async s =>
            {
                var start = s.StartInGymAsync(gymId);
                await s.CloseAsync();
                await start;
            });
        }, parameters: parameters);

        Assert.Equal(1, closed);
    }

    // Somebody who logged a climb by grade in one gym.
    private static async Task<(User Climber, Guid GymId)> ClimberAsync(WallTestHarness h)
    {
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        await using var db = h.CreateContext();
        db.GymAscents.Add(new GymAscent { UserId = sam.Id, GymId = gymId, Grade = "6A", Type = AttemptType.Send, LoggedAt = DateTimeOffset.UtcNow.AddDays(-1) });
        await db.SaveChangesAsync();
        return (sam, gymId);
    }

    private static IWallService WallsOf(params string[] names)
    {
        var walls = Substitute.For<IWallService>();
        walls.GetMyWallsAsync().Returns(names.Select(n => new Wall { Id = Guid.NewGuid(), Name = n }).ToList());
        return walls;
    }

    private static Task<GymPageKit> OpenAsync(
        WallTestHarness h, User who, IWallService walls, Func<GymPageKit, Task>? whileOpen = null, IGymService? gyms = null, IKioskContext? kiosk = null,
        Dictionary<string, object?>? parameters = null) =>
        GymPageKit.RenderAsync<StartSessionSheet>(h, who, "activity", parameters, walls: walls, gyms: gyms, whileOpen: whileOpen, kiosk: kiosk);
}
