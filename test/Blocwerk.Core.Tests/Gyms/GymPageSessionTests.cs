// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A grade tapped on a gym's page belongs to a session there: without one the page asks first, and only a tap makes it ask.</summary>
public sealed class GymPageSessionTests
{
    private const string Question = "Are you climbing now, or was it earlier?";
    private const string Here = "in a session here</span>";

    [Fact]
    public async Task WithoutASession_TheTapAsks_AndClimbingNow_KeepsTheGradeAndLogsIt()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);

        await OpenAsync(h, sam, gymId, async kit =>
        {
            Assert.DoesNotContain(Question, kit.HtmlNow());
            await PickAsync(kit, "6A+");
            Assert.Contains(Question, kit.HtmlNow());
            Assert.Contains($"/session/past?gym={gymId}&amp;grade=6A%2B", kit.HtmlNow());

            // Behind the question nothing is logged, whatever reaches the pad.
            await LogAsync(kit, "6A+");
            Assert.Empty((await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 5)).Ascents);

            await kit.TapAsync<GymSessionSheet>(sheet => sheet.StartAsync());
            Assert.DoesNotContain(Question, kit.HtmlNow());
            Assert.Contains(Here, kit.HtmlNow());
            Assert.Contains("aria-label=\"Log 6A&#x2B;\"", kit.HtmlNow());

            await LogAsync(kit, "6A+");
            Assert.Equal("6A+", Assert.Single((await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 5)).Ascents).Grade);
        });

        Assert.Equal(gymId, (await GymKit.SessionsAs(h, sam).GetActiveSessionAsync())!.GymId);
    }

    [Fact]
    public async Task Cancel_LetsTheGradeGo_AndStartsNothing()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);

        await OpenAsync(h, sam, gymId, async kit =>
        {
            await PickAsync(kit, "6B");
            await kit.TapAsync<GymPage>(page =>
            {
                page.CloseSessionSheet();
                return Task.CompletedTask;
            });

            Assert.DoesNotContain(Question, kit.HtmlNow());
            Assert.DoesNotContain("Log 6B", kit.HtmlNow());
        });

        Assert.Null(await GymKit.SessionsAs(h, sam).GetActiveSessionAsync());
    }

    [Fact]
    public async Task ASessionElsewhere_IsNamed_AndEndedOnlyByTheStart()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var ((gymId, _), (other, _)) = (await GymKit.GymAsync(h, "Here"), await GymKit.GymAsync(h, "Kegelhof"));
        var before = await GymKit.SessionsAs(h, sam).StartGymSessionAsync(other);

        await OpenAsync(h, sam, gymId, async kit =>
        {
            await PickAsync(kit, "6B");
            Assert.Contains("in a session at Kegelhof.", kit.HtmlNow());
            Assert.Contains(">End it and start here</button>", kit.HtmlNow());
            Assert.Null(await EndOfAsync(h, before.Id));

            await kit.TapAsync<GymSessionSheet>(sheet => sheet.StartAsync());
            Assert.Contains(Here, kit.HtmlNow());
        });

        Assert.NotNull(await EndOfAsync(h, before.Id));
    }

    [Fact]
    public async Task ASessionBegunMeanwhile_IsNamed_NotEnded()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var ((gymId, _), (other, _)) = (await GymKit.GymAsync(h, "Here"), await GymKit.GymAsync(h, "Kegelhof"));

        await OpenAsync(h, sam, gymId, async kit =>
        {
            await PickAsync(kit, "6B");
            var onThePhone = await GymKit.SessionsAs(h, sam).StartGymSessionAsync(other);
            await kit.TapAsync<GymSessionSheet>(sheet => sheet.StartAsync());

            Assert.Contains("nothing was started", kit.HtmlNow());
            Assert.Contains("in a session at Kegelhof.", kit.HtmlNow());
            Assert.Null(await EndOfAsync(h, onThePhone.Id));
            Assert.Equal(other, (await GymKit.SessionsAs(h, sam).GetActiveSessionAsync())!.GymId);
        });
    }

    [Fact]
    public async Task ASessionThatEndedElsewhere_IsNoticedByTheTap_AndAnEndAloneAsksNothing()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.SessionsAs(h, sam).StartGymSessionAsync(gymId);

        await OpenAsync(h, sam, gymId, async kit =>
        {
            Assert.Contains(Here, kit.HtmlNow());
            await PickAsync(kit, "6B");
            Assert.DoesNotContain(Question, kit.HtmlNow());

            // Ended on the phone, and the page hears of it: the grade goes, nothing asks.
            await GymKit.SessionsAs(h, sam).EndSessionAsync();
            await kit.Sessions.RefreshAsync();
            Assert.DoesNotContain(Question, kit.HtmlNow());
            Assert.DoesNotContain("Log 6B", kit.HtmlNow());

            await GymKit.SessionsAs(h, sam).StartGymSessionAsync(gymId);
            await kit.Sessions.RefreshAsync();
            await GymKit.SessionsAs(h, sam).EndSessionAsync();
            await PickAsync(kit, "6C");
            Assert.Contains(Question, kit.HtmlNow());
        });
    }

    private static Task OpenAsync(WallTestHarness h, User who, Guid gymId, Func<GymPageKit, Task> whileOpen) =>
        GymPageKit.RenderAsync<GymPage>(h, who, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId }, whileOpen: whileOpen);

    // As the buttons do it: the event arrives at the component, which draws itself again afterwards.
    private static Task PickAsync(GymPageKit kit, string grade) => kit.TapAsync<GradePad>(pad => pad.Pick(grade));

    private static Task LogAsync(GymPageKit kit, string grade) => kit.TapAsync<GradePad>(pad => pad.LogAsync(grade, AttemptType.Send));

    private static async Task<DateTimeOffset?> EndOfAsync(WallTestHarness h, Guid sessionId)
    {
        await using var db = h.CreateContext();
        return await db.ClimbingSessions.Where(s => s.Id == sessionId).Select(s => s.EndedAt).SingleAsync();
    }
}
