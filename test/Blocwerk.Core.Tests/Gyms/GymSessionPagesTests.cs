// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Sessions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The session page and the past session, in a gym.</summary>
public sealed class GymSessionPagesTests
{
    [Fact]
    public async Task ASessionInAGym_HasThePad_ItsClimbs_AndTheWayToTheGym()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h, "Kegelhof");
        await GymKit.SessionsAs(h, sam).StartGymSessionAsync(gymId);

        await GymPageKit.RenderAsync<SessionPage>(h, sam, "session", whileOpen: async kit =>
        {
            Assert.Matches($"<a href=\"/gyms/{gymId}\" class=\"session-wall\"[^>]*>Kegelhof</a>", kit.HtmlNow());
            Assert.Matches($"<a href=\"/gyms/{gymId}\" class=\"btn-secondary session-go\"[^>]*>Go to gym</a>", kit.HtmlNow());
            Assert.Contains("Nothing yet.", kit.HtmlNow());

            await kit.The<GradeLogger>().LogAsync(new GradeTick("6B", AttemptType.Flash));
            Assert.DoesNotContain("Nothing yet.", kit.HtmlNow());
        });

        Assert.Equal(gymId, Assert.Single((await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 5)).Ascents).GymId);
    }

    [Fact]
    public async Task APastSessionInAGym_NamesIt_AndCancelLeadsBackThere()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h, "Kegelhof");

        var html = (await GymPageKit.RenderAsync<PastSessionPage>(h, sam, PastSessionPage.Href(gymId, "6A+")[1..])).Html;

        Assert.Contains(">Kegelhof</p>", html);
        Assert.Contains($"href=\"/gyms/{gymId}\"", html);
        Assert.Contains(">Next: add climbs</button>", html);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("hidden")]
    [InlineData("no id")]
    public async Task APastSession_InAGymThatIsNotThere_IsNotAddedInNoPlaceInstead(string which)
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Kegelhof");
        await GymKit.HideAsync(h, gymId);
        var id = which switch { "hidden" => gymId.ToString(), "unknown" => Guid.NewGuid().ToString(), _ => "x" };

        var html = (await GymPageKit.RenderAsync<PastSessionPage>(h, owner, $"session/past?gym={id}")).Html;

        Assert.Contains("Gym not found.", html);
        Assert.DoesNotContain("Next: add climbs", html);
    }

    [Theory]
    [InlineData(true, "6A+", true)]
    [InlineData(false, "V3", true)]
    [InlineData(false, "6A+", false)]
    [InlineData(true, "easy", false)]
    public async Task TheGradeThatWasTapped_IsPickedFromTheStart_InTheClimbersScale(bool font, string grade, bool picked)
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        sam.PreferFontGrades = font;

        var html = (await GymPageKit.RenderAsync<GradeLogger>(h, sam, "session/past", new() { [nameof(GradeLogger.StartWith)] = grade })).Html;

        Assert.Equal(picked, html.Contains("How did it go?", StringComparison.Ordinal));
    }
}
