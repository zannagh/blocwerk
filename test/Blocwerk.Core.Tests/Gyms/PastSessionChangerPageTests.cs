// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Pages.Sessions;
using Microsoft.JSInterop;
using NSubstitute;
using static Blocwerk.Core.Tests.LogMoveKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>"Change day or length" under Finish logging: pick a new start and length, see where it went, take it back.</summary>
public sealed class PastSessionChangerPageTests
{
    private const string PickFormat = "yyyy-MM-ddTHH:mm";

    [Fact]
    public async Task TheSessionMovedToAPickedDay_SaysWhereItWent_TakesItsClimbs_AndUndoPutsItBack()
    {
        using var h = new WallTestHarness();
        var (session, _) = await OpenAsync(h, 30);
        var to = PastChangeKit.To;

        await RenderAsync(h, async kit =>
        {
            var changer = kit.The<PastSessionChanger>();
            await kit.TapAsync<PastSessionChanger>(c => c.OpenAsync());
            Assert.True(changer.IsOpen);
            Assert.Contains(">Move</button>", kit.HtmlNow(), StringComparison.Ordinal);
            Assert.Contains($"value=\"{Day.ToString(PickFormat, CultureInfo.InvariantCulture)}\"", kit.HtmlNow(), StringComparison.Ordinal);

            changer.Pick(to.ToString(PickFormat, CultureInfo.InvariantCulture));
            changer.PickLength(60);
            await kit.TapAsync<PastSessionChanger>(c => c.ChangeAsync());

            Assert.StartsWith($"Moved to {to.ToString("ddd d MMM", CultureInfo.InvariantCulture)}, 10:00", changer.Answer, StringComparison.Ordinal);
            Assert.True(changer.CanUndo);
            Assert.False(changer.IsOpen);
            Assert.Contains("1 h</span>", kit.HtmlNow(), StringComparison.Ordinal);
            var moved = await PastChangeKit.StoredAsync(h, session.Id);
            Assert.Equal((to, to.AddMinutes(60)), (moved.StartedAt, moved.EndedAt!.Value));
            Assert.Equal([to.AddMinutes(30)], await PastChangeKit.TickTimesAsync(h, session.ActivityId!.Value));

            await kit.TapAsync<PastSessionChanger>(c => c.UndoAsync());

            Assert.Equal((PastSessionChanger.MovedBack, false), (changer.Answer, changer.CanUndo));
            var back = await PastChangeKit.StoredAsync(h, session.Id);
            Assert.Equal((Day, Day.AddHours(2)), (back.StartedAt, back.EndedAt!.Value));
            Assert.Equal([Day.AddMinutes(30)], await PastChangeKit.TickTimesAsync(h, session.ActivityId!.Value));
        });
    }

    [Fact]
    public async Task AShorterLengthThatHoldsAClimbAtTheEnd_SaysSo_AndOffersNoUndo()
    {
        using var h = new WallTestHarness();
        var (session, _) = await OpenAsync(h, 100);

        await RenderAsync(h, async kit =>
        {
            var changer = kit.The<PastSessionChanger>();
            await kit.TapAsync<PastSessionChanger>(c => c.OpenAsync());
            changer.PickLength(60);
            await kit.TapAsync<PastSessionChanger>(c => c.ChangeAsync());

            Assert.Contains("1 climb", changer.Answer, StringComparison.Ordinal);
            Assert.False(changer.CanUndo);
            Assert.DoesNotContain(">Undo</button>", kit.HtmlNow(), StringComparison.Ordinal);
            Assert.Equal([Day.AddMinutes(60)], await PastChangeKit.TickTimesAsync(h, session.ActivityId!.Value));
        });
    }

    [Fact]
    public async Task AStartThatWouldEndInTheFuture_IsRefusedInThePicker_InPlainWords_AndNothingMoves()
    {
        using var h = new WallTestHarness();
        var (session, _) = await OpenAsync(h, 30);

        await RenderAsync(h, async kit =>
        {
            var changer = kit.The<PastSessionChanger>();
            await kit.TapAsync<PastSessionChanger>(c => c.OpenAsync());
            changer.Pick(DateTime.UtcNow.AddDays(1).ToString(PickFormat, CultureInfo.InvariantCulture));
            await kit.TapAsync<PastSessionChanger>(c => c.ChangeAsync());

            Assert.Equal("This session would end in the future. Please check the start and the length.", changer.Error);
            Assert.True(changer.IsOpen);
            Assert.Null(changer.Answer);
            Assert.Contains("role=\"alert\"", kit.HtmlNow(), StringComparison.Ordinal);
            Assert.Equal(Day, (await PastChangeKit.StoredAsync(h, session.Id)).StartedAt);
        });
    }

    [Fact]
    public async Task AnEntryWithItsTimesFromAppleHealth_IsNotOffered()
    {
        using var h = new WallTestHarness();
        var (session, _) = await OpenAsync(h, 30);
        await ChangeActivityAsync(h, session.ActivityId!.Value, a => (a.HealthStart, a.HealthEnd) = (Day, Day.AddHours(2)));

        var kit = await RenderAsync(h);

        Assert.Contains(">Finish logging</button>", kit.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Change day or length", kit.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePageOffersIt_UnderFinishLogging()
    {
        using var h = new WallTestHarness();
        await OpenAsync(h, 30);

        var html = (await RenderAsync(h)).Html;

        var finish = html.IndexOf(">Finish logging</button>", StringComparison.Ordinal);
        var change = html.IndexOf(">Change day or length</button>", StringComparison.Ordinal);
        Assert.InRange(finish, 0, change);
    }

    // The home wall's session added afterwards, two hours from Day, with a tick at each minute given, open for logging.
    private static async Task<(ClimbingSession Session, List<Attempt> Ticks)> OpenAsync(WallTestHarness h, params int[] minutesIn)
    {
        var past = await PastChangeKit.PastAsync(h, await BoulderAsync(h), minutesIn);
        await PastLoggingKit.SetOpenedAtAsync(h, past.Session.Id, DateTimeOffset.UtcNow);
        return past;
    }

    private static Task<GymPageKit> RenderAsync(WallTestHarness h, Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<PastLoggingPage>(h, h.Owner, "session/logging", js: Substitute.For<IJSRuntime>(), whileOpen: whileOpen);
}
