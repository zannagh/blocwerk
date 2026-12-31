// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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
