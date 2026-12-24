// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>A reader of the V scale: the bubble speaks in the scale of the label it sits on.</summary>
public sealed class DisputedGradeMarkScaleTests
{
    [Fact]
    public async Task OnTheWallList_TheStoredFontGrade_KeepsAFontBubble()
    {
        await using var f = new CircuitCacheFixture();
        var h = f.Harness;
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Slab King", "6B+", [new(holds[0].Id)]);
        var reader = await h.AddMemberAsync("reader", WallRole.Member);
        reader.PreferFontGrades = false;
        await DisputeAsync(h, boulder.Id, "6B+");
        h.ActingUser = reader;

        var html = await InBetweenGradesCardTests.RenderWallAsync(f, query: "?view=boulders&style=all");

        Assert.Contains("class=\"dispute-bubble\">6C?<", html, StringComparison.Ordinal);
        Assert.Contains("Grade 6B&#x2B;, disputed, counts as about 6C for now", html, StringComparison.Ordinal);
        Assert.DoesNotContain("V5", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnASectionsPage_WhichShowsV_TheBubbleIsV()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var boulderId = await SectionKit.BoulderAsync(h, w);
        await using (var db = h.CreateContext())
        {
            (await db.Boulders.IgnoreQueryFilters().SingleAsync(b => b.Id == boulderId)).Grade = "6B+";
            await db.SaveChangesAsync();
        }

        await DisputeAsync(h, boulderId, "6B+");
        var reader = await GymKit.AccountAsync(h, "reader");
        reader.PreferFontGrades = false;

        var page = await GymPageKit.RenderAsync<SectionPage>(h, reader, $"gyms/{w.GymId}/sections/{w.SectionId}", new()
        {
            [nameof(SectionPage.GymId)] = w.GymId,
            [nameof(SectionPage.SectionId)] = w.SectionId,
        });

        Assert.Contains("class=\"dispute-bubble\">V5?<", page.Html, StringComparison.Ordinal);
        Assert.Contains("Grade V4&#x2B;, disputed, counts as about V5 for now", page.Html, StringComparison.Ordinal);
    }

    // One vote for 7A against 6B+: the average is nearest 6C, on the V scale V5.
    private static async Task DisputeAsync(WallTestHarness h, Guid boulderId, string against)
    {
        var voter = await GymKit.AccountAsync(h, "voter");
        await using var db = h.CreateContext();
        db.GradeVotes.Add(new GradeVote { BoulderId = boulderId, UserId = voter.Id, Grade = "7A", Against = against, FromProposal = true });
        await db.SaveChangesAsync();
    }
}
