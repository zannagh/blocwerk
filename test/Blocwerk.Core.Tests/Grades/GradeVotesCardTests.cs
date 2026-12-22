// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>What the boulder page shows of the votes to somebody who may vote, who voted, and who decides.</summary>
public sealed class GradeVotesCardTests
{
    [Fact]
    public async Task ItAsksAfterALog_ThenShrinksToOneLine_AndASetterIsNotAsked()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var visitor = await h.AddMemberAsync("nolog@test", Enums.WallRole.Member);
        var climber = await s.ClimberAsync("climber");

        Assert.DoesNotContain("Felt like", await RenderAsync(s, visitor), StringComparison.Ordinal);
        Assert.DoesNotContain("Felt like", await RenderAsync(s, s.Setter), StringComparison.Ordinal);
        var asked = await RenderAsync(s, climber);
        Assert.Contains("Felt right!", asked, StringComparison.Ordinal);
        Assert.Matches(">5\\+</button>[\\s\\S]*<select[\\s\\S]*>6A\\+</button>", asked);

        await s.VoteAsync(climber, "6A");
        var voted = await RenderAsync(s, climber);
        Assert.Contains("Your vote: 6A, felt right", voted, StringComparison.Ordinal);
        Assert.DoesNotContain("grade-dispute", voted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADispute_IsShownToMembers_AndOnlyTheSetterGetsTheButtons()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        await s.VoteAsync(await s.ClimberAsync("anna"), "6B");

        var member = await RenderAsync(s, await h.AddMemberAsync("nolog@test", Enums.WallRole.Member));
        Assert.Contains("Votes: 6A 1, the setter&#x27;s grade; 6B 1", member, StringComparison.Ordinal);
        Assert.DoesNotContain("Move to", member, StringComparison.Ordinal);

        var setter = await RenderAsync(s, s.Setter);
        Assert.Contains("Move to 6B", setter, StringComparison.Ordinal);
        Assert.Contains("Keep 6A", setter, StringComparison.Ordinal);

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision(null));
        Assert.DoesNotContain("grade-dispute", await RenderAsync(s, s.Setter), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABoulderWithoutAGrade_AsksWhichOne_AndTheSetterMayTakeIt()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, grade: null);
        var climber = await s.ClimberAsync("climber");
        var asked = await RenderAsync(s, climber);
        Assert.Contains("Which grade?", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("Felt right!", asked, StringComparison.Ordinal);

        await s.VoteAsync(climber, "6B");
        var setter = await RenderAsync(s, s.Setter);
        Assert.Contains("no grade yet", setter, StringComparison.Ordinal);
        Assert.Contains("Make it 6B", setter, StringComparison.Ordinal);
        Assert.Contains("Leave it without", setter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnTheVScale_GradesThatReadTheSame_ShareAColumn_AndTheButtonSaysTheFontGrade()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        await s.VoteAsync(await s.ClimberAsync("anna"), "5+");
        await using (var db = h.CreateContext())
        {
            (await db.Users.FindAsync(s.Setter.Id))!.PreferFontGrades = false;
            await db.SaveChangesAsync();
        }

        s.Setter.PreferFontGrades = false;
        var html = await RenderAsync(s, s.Setter);

        Assert.Contains("Votes: V2 2, the setter&#x27;s grade", html, StringComparison.Ordinal);
        Assert.Contains("Move to 5+", html.Replace("&#x2B;", "+", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync(GradeVoteScenario s, User user)
    {
        var votes = s.As(user);
        await using var services = new ServiceCollection()
            .AddSingleton<IGradeVoteService>(votes)
            .AddSingleton<ICurrentUserService>(s.Harness.CurrentUser)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(GradeVotes.BoulderId)] = s.BoulderId });
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<GradeVotes>(parameters)).ToHtmlString())
            is { } html ? html.Replace("&#x2B;", "+", StringComparison.Ordinal) : string.Empty;
    }
}
