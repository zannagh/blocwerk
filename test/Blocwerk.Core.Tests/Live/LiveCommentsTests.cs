// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Live;

/// <summary>Another person's comment shows on an open boulder page without a reload, on a wall and in a gym's section.</summary>
public sealed class LiveCommentsTests
{
    [Fact]
    public async Task InASection_WithTheFeedOn_TheNamesStayAsTheSectionGivesThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var named = await GymSectionNamesTests.PersonAsync(h, "Berthold", shares: true);
        var (unnamed, reader) = (await GymKit.AccountAsync(h, "Annabel"), await GymKit.AccountAsync(h, "reader"));
        await new ClimberKit(h, named).Comments.AddCommentAsync(w.BoulderId, "Nice heel hook");
        await new ClimberKit(h, unnamed).Comments.AddCommentAsync(w.BoulderId, "Too far for me");

        // Blocked: who shares is left out, who does not stays under the made-up name, or the gap would say who it is.
        var blockedNamed = await GymSectionNamesTests.PersonAsync(h, "Cornelius", shares: true);
        var blockedUnnamed = await GymKit.AccountAsync(h, "Dorothea");
        await new ClimberKit(h, blockedNamed).Comments.AddCommentAsync(w.BoulderId, "Feet stay low");
        await new ClimberKit(h, blockedUnnamed).Comments.AddCommentAsync(w.BoulderId, "Heel goes high");
        await using (var db = h.CreateContext())
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = reader.Id, BlockedId = blockedNamed.Id });
            db.UserBlocks.Add(new UserBlock { BlockerId = reader.Id, BlockedId = blockedUnnamed.Id });
            await db.SaveChangesAsync();
        }

        var (listed, _) = await new ClimberKit(h, reader).Comments.GetCommentsAsync(w.BoulderId);
        Assert.Equal(["Heel goes high", "Nice heel hook", "Too far for me"], listed.Select(c => c.Text).Order());
        await using var world = await LiveWorld.StartAsync(h);
        var circuit = world.Open(reader);

        await GymPageKit.RenderAsync<SectionBoulderPage>(
            h,
            reader,
            $"gyms/{w.GymId}/boulders/{w.BoulderId}",
            new() { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId },
            more: x => x.AddSingleton(circuit.Cache),
            whileOpen: async kit =>
            {
                await CircuitCacheFixture.WaitUntilAsync(() => kit.HtmlNow().Contains("Too far for me", StringComparison.Ordinal));
                Assert.Contains("Berthold", kit.HtmlNow(), StringComparison.Ordinal);
                Assert.DoesNotContain("Annabel", kit.HtmlNow(), StringComparison.Ordinal);
                Assert.DoesNotContain(">Ghost<", kit.HtmlNow(), StringComparison.Ordinal);
                Assert.Contains("Heel goes high", kit.HtmlNow(), StringComparison.Ordinal);
                Assert.DoesNotContain("Feet stay low", kit.HtmlNow(), StringComparison.Ordinal);
                Assert.DoesNotContain("Cornelius", kit.HtmlNow(), StringComparison.Ordinal);
                Assert.DoesNotContain("Dorothea", kit.HtmlNow(), StringComparison.Ordinal);

                // And still after the list was read again because a comment arrived.
                await new ClimberKit(h, named).Comments.AddCommentAsync(w.BoulderId, "One more go");
                await CircuitCacheFixture.WaitUntilAsync(() => kit.HtmlNow().Contains("One more go", StringComparison.Ordinal));
                Assert.Contains("Berthold", kit.HtmlNow(), StringComparison.Ordinal);
                Assert.DoesNotContain(">Ghost<", kit.HtmlNow(), StringComparison.Ordinal);
                Assert.DoesNotContain("Dorothea", kit.HtmlNow(), StringComparison.Ordinal);
            });
    }

    [Fact]
    public async Task OnAWall_ACommentArrives_AndLeavesAgain()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var writer = await h.AddMemberAsync("writer", WallRole.Member);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Slab", "6A", [new BoulderHoldInput(holds[0].Id)]);
        await using var world = await LiveWorld.StartAsync(h);
        var reader = world.Open(h.Owner);
        await using var page = await LivePage<BoulderComments>.OpenAsync(
            s => s.AddSingleton(reader.Cache).AddSingleton<ICommentService>(new ClimberKit(h, h.Owner).Comments),
            new() { ["WallId"] = h.WallId, ["BoulderId"] = boulder.Id, ["CurrentUserId"] = h.Owner.Id });

        var comments = new ClimberKit(h, writer).Comments;
        var comment = await comments.AddCommentAsync(boulder.Id, "Nice heel hook");
        await page.ShowsAsync("Nice heel hook");

        await comments.DeleteCommentAsync(comment.Id);
        await page.NoLongerShowsAsync("Nice heel hook");
    }

    [Fact]
    public async Task InASection_ACommentArrives_UnderTheMadeUpName_AndLeavesAgain()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (writer, reader) = (await GymKit.AccountAsync(h, "writer"), await GymKit.AccountAsync(h, "reader"));
        await using var world = await LiveWorld.StartAsync(h);
        var circuit = world.Open(reader);

        await GymPageKit.RenderAsync<SectionBoulderPage>(
            h,
            reader,
            $"gyms/{w.GymId}/boulders/{w.BoulderId}",
            new() { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId },
            more: s => s.AddSingleton(circuit.Cache),
            whileOpen: async kit =>
            {
                var comments = new ClimberKit(h, writer).Comments;
                var comment = await comments.AddCommentAsync(w.BoulderId, "Nice heel hook");
                await CircuitCacheFixture.WaitUntilAsync(() => kit.HtmlNow().Contains("Nice heel hook", StringComparison.Ordinal));
                Assert.DoesNotContain(writer.DisplayName, kit.HtmlNow(), StringComparison.OrdinalIgnoreCase);

                await comments.DeleteCommentAsync(comment.Id);
                await CircuitCacheFixture.WaitUntilAsync(() => !kit.HtmlNow().Contains("Nice heel hook", StringComparison.Ordinal));
            });
    }
}
