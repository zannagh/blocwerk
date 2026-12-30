// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net.Http.Headers;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Holds.Colors;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Core.WallUndo;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the calls that change a wall answer: a panel update, the first photo, undo, start again and colours.</summary>
public sealed class WallUpdateAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task APanelUpdatesCalls_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var view = RefreshAnswerSeed.View(h.WallId, Id);
        var refreshes = Substitute.For<IWallRefreshService>();
        refreshes.PeekCurrentAsync(h.WallId).Returns(view);
        refreshes.BeginAsync(h.WallId).Returns(view);
        refreshes.RecheckAsync(Id).Returns(RefreshRecheckOutcome.Queued, RefreshRecheckOutcome.Running);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(refreshes).AddSingleton(Audit(h)));
        var wall = $"/api/walls/{h.WallId}/refresh";

        await host.AnswersAsDescribedAsync("GET", wall);
        await host.AnswersAsDescribedAsync("POST", wall);
        await host.AnswersAsDescribedAsync("GET", $"{wall}/{Id}");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/{Id}/summary");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/{Id}/recheck");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/{Id}/recheck");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/{Id}/apply", """{"decisionsVersion":"v1"}""");
    }

    [Fact]
    public async Task AnUploadedFile_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var refreshes = Substitute.For<IWallRefreshService>();
        refreshes.GetWallIdAsync(Id).Returns(h.WallId);
        refreshes.AddPhotoAsync(default, default, default!, default).ReturnsForAnyArgs(RefreshAnswerSeed.Photo());
        await using var host = await AnswerHost.StartAsync(
            h,
            services => services.AddSingleton(refreshes).AddSingleton(Audit(h)).AddSingleton(new WallCapturePipelineOptions()),
            app => app.MapWallRefreshUpload());

        await host.AnswersAsDescribedAsync("POST", $"/api/refreshes/{Id}/files?name=a.jpg", new ByteArrayContent([0xFF, 0xD8, 1]));
    }

    [Fact]
    public async Task TheFirstPhoto_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        var wallId = await DeviceWallPhotoControllerTests.EmptyWallAsync(h);
        var hashes = Substitute.For<IAssetHashReader>();
        hashes.WallPhotosAsync(default!, default)
            .ReturnsForAnyArgs(new Dictionary<Guid, string> { [wallId] = "abc" });
        await using var host = await AnswerHost.StartAsync(
            h,
            services => services.AddSingleton(hashes)
                .AddSingleton(Substitute.For<IWallService>())
                .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory)));
        var photo = new ByteArrayContent(PrivacyPhotos.GpsJpeg());
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

        await host.AnswersAsDescribedAsync("PUT", $"/api/v1/walls/{wallId}/photo?clientRequestId={Id}", photo);
    }

    [Fact]
    public async Task TheOffersToStartAgainAndToUndo_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var processing = Substitute.For<IWallScanProcessService>();
        processing.GetStartAgainAsync(default, default).ReturnsForAnyArgs(new ScanStartAgain(Id, 1, 30, 25, "A boulder is set."));
        var undo = Substitute.For<IWallUndoService>();
        undo.PreviewAsync(default, default).ReturnsForAnyArgs(new WallUndoPreview(
            Id, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "1", 1, ["a"], ["b"], ["c"], ["d"], 1, WallUndoModelKind.Unchanged));
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(processing).AddSingleton(undo));
        var wall = $"/api/v1/walls/{h.WallId}";

        await host.AnswersAsDescribedAsync("GET", $"{wall}/start-again");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/update-undo");
    }

    [Fact]
    public async Task SuggestingColours_AnswersTheCounts()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var report = new HoldColorProposalReport();
        report.AddWritten(new HoldColorPlanEntry(Guid.NewGuid(), "blue", true, false, HoldColorVerdict.Proposed));
        report.AddUnset(HoldColorVerdict.TooFewPixels, 2);
        var proposals = Substitute.For<IHoldColorProposalService>();
        proposals.SuggestMissingAsync(default, default).ReturnsForAnyArgs(report);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(proposals).AddSingleton(Audit(h)));

        await host.AnswersAsDescribedAsync("POST", $"/api/walls/{h.WallId}/holds/suggest-colors");
    }

    private static ApiWriteAudit Audit(WallTestHarness h) =>
        new(new ChangeJournal(h.CreateContext), h.CurrentUser, NullLogger<ApiWriteAudit>.Instance);
}
