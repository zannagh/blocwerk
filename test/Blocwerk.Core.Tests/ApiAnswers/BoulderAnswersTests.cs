// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net.Http.Headers;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The app's calls on a wall's boulder: set, act on, look back at, and its beta clips.</summary>
public sealed class BoulderAnswersTests
{
    private static readonly byte[] Clip = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    [Fact]
    public async Task ACreate_ItsReplay_AndARevise_AnswerTheSavedBoulder()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        await using var host = await AnswerHost.StartAsync(h, services => Setter(services, h));
        var boulders = $"/api/v1/walls/{h.WallId}/boulders";
        var id = Guid.NewGuid();
        var create = $$"""
            {"id":"{{id}}","clientRequestId":"{{Guid.NewGuid()}}","name":"Crimp line","grade":"6B+",
             "holds":[{"holdId":"{{holds[0].Id}}"},{"holdId":"{{holds[1].Id}}"}]}
            """;

        await host.AnswersAsDescribedAsync("POST", boulders, create);
        await host.AnswersAsDescribedAsync("POST", boulders, create);
        await host.AnswersAsDescribedAsync("PUT", $"{boulders}/{id}", $$"""{"clientRequestId":"{{Guid.NewGuid()}}","name":"Renamed"}""");
    }

    [Fact]
    public async Task TheActionsOnABoulder_AnswerItsNewState()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var draft = await h.BoulderService.CreateBoulderAsync(h.WallId, "Draft", "6A", [new BoulderHoldInput(holds[0].Id)], isDraft: true);
        var historic = await h.BoulderService.CreateBoulderAsync(h.WallId, "Old", "6A", [new BoulderHoldInput(holds[1].Id)]);
        var child = await h.BoulderService.CreateBoulderAsync(h.WallId, "Child", "6B", [new BoulderHoldInput(holds[2].Id)]);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == historic.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.IsHistoric, true));
            await db.Boulders.Where(b => b.Id == child.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.NeedsReview, true));
        }

        await using var host = await AnswerHost.StartAsync(h, services => Setter(services, h));
        var boulders = $"/api/v1/walls/{h.WallId}/boulders";

        await host.AnswersAsDescribedAsync("POST", $"{boulders}/{draft.Id}/publish");
        await host.AnswersAsDescribedAsync("POST", $"{boulders}/{historic.Id}/archive");
        await host.AnswersAsDescribedAsync("POST", $"{boulders}/{historic.Id}/unarchive");
        await host.AnswersAsDescribedAsync("POST", $"{boulders}/{child.Id}/confirm-review");
        await host.AnswersAsDescribedAsync("PUT", $"{boulders}/{child.Id}/parent", $$"""{"parentId":"{{draft.Id}}"}""");
        await host.AnswersAsDescribedAsync("PUT", $"{boulders}/{draft.Id}/variants", $$"""{"variantIds":["{{child.Id}}"]}""");
    }

    [Fact]
    public async Task ThePreSelection_AndTheThenView_AnswerHolds()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0, generation: GenerationReadScenario.Current);
        var newer = await GenerationReadScenario.AddHoldsAsync(h, GenerationReadScenario.Current, 2);
        var older = await GenerationReadScenario.AddHoldsAsync(h, GenerationReadScenario.Current - 1, 2);
        await GenerationReadScenario.LinkAsync(h, older, newer);
        var boulder = await GenerationReadScenario.AddBoulderAsync(h, h.WallId, newer);
        await ShapeAsync(h, older[0]);
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelsAsync(Arg.Any<Guid>()).Returns(Task.FromResult<IReadOnlyList<WallPanelInfo>>([]));
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.BoulderService)
            .AddSingleton(h.WallService)
            .AddSingleton(panels));
        var route = $"/api/v1/walls/{h.WallId}/boulders/{boulder}";

        await host.AnswersAsDescribedAsync("GET", $"{route}/revise-prefill");
        await host.AnswersAsDescribedAsync("GET", $"{route}/then");
    }

    [Fact]
    public async Task TheClipsOfABoulder_AreListed_Uploaded_AndDeleted()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        var clip = await h.BetaVideoService.AddVideoAsync(boulder, Clip, "video/mp4", [0xFF, 0xD8, 1], "old.mp4");
        var settings = new BlocwerkSettings();
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.BoulderService)
            .AddSingleton(h.BetaVideoService)
            .AddSingleton(h.BetaStorage)
            .AddSingleton(settings)
            .AddSingleton(new BetaVideoQuota(h.DbContextFactory, h.CurrentUser, settings))
            .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory)));
        var videos = $"/api/v1/walls/{h.WallId}/boulders/{boulder}/beta-videos";

        await host.AnswersAsDescribedAsync("GET", videos);
        using var upload = Upload();
        await host.AnswersAsDescribedAsync("POST", $"{videos}?clientRequestId={Guid.NewGuid()}", upload);
        await host.AnswersAsDescribedAsync("DELETE", $"{videos}/{clip.Id}?clientRequestId={Guid.NewGuid()}");
    }

    private static void Setter(IServiceCollection services, WallTestHarness h) => services
        .AddSingleton(h.BoulderService)
        .AddSingleton(h.WallHoldTypes)
        .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory));

    private static MultipartFormDataContent Upload()
    {
        var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(Clip);
        part.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        content.Add(part, "file", "beta.mp4");

        // The route refuses an upload without a length, and the test server sends one only once it is computed.
        content.Headers.ContentLength = content.Headers.ContentLength;
        return content;
    }

    // An outline, a hole and both directions, so the hold's nested fields are in the answer.
    private static async Task ShapeAsync(WallTestHarness h, Guid holdId)
    {
        await using var db = h.CreateContext();
        var hold = await db.Holds.SingleAsync(x => x.Id == holdId);
        hold.Color = "red";
        hold.HandType = HoldHandType.Crimp;
        hold.ShapePoints = Ring();
        hold.ShapeControlPoints = Ring();
        hold.ShapeHoles = [Ring()];
        hold.PullDx = 0;
        hold.PullDy = 1;
        hold.SqueezeDx = 1;
        hold.SqueezeDy = 0;
        await db.SaveChangesAsync();
    }

    private static List<ShapePoint> Ring() =>
        [new ShapePoint { Dx = -0.01, Dy = -0.01 }, new ShapePoint { Dx = 0.01, Dy = -0.01 }, new ShapePoint { Dx = 0, Dy = 0.01 }];
}
