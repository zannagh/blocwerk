// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.ScanView;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the app's calls on a wall's scans answer: upload, processing and the scan's pictures.</summary>
public sealed class ScanAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task AScansUpload_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var scans = Substitute.For<IWallScanService>();
        var state = ScanAnswerSeed.Upload(h.WallId, Id);
        scans.BeginAsync(default, default!, default).ReturnsForAnyArgs(state);
        scans.CommitAsync(default, default, default).ReturnsForAnyArgs(state);
        scans.GetAsync(default, default, default).ReturnsForAnyArgs(state);
        scans.GetFileAsync(default, default, default!, default).ReturnsForAnyArgs(ScanFileProgress.Of(Id, "photo.jpg", 100, 50));
        scans.PutPackAsync(default, default, default, default!, default).ReturnsForAnyArgs(new ScanPackResult(Id, ["photo.jpg"]));
        await using var host = await AnswerHost.StartAsync(
            h,
            services => services.AddSingleton(scans).AddWallScanRateLimit(),
            app => app.MapWallScans());
        var wall = $"/api/walls/{h.WallId}/scans";

        await host.AnswersAsDescribedAsync("POST", wall, "{}");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/{Id}/commit", "{}");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/{Id}");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/{Id}/files/photo.jpg");
        await host.AnswersAsDescribedAsync("PUT", $"{wall}/{Id}/packs", new ByteArrayContent([0, 1, 2]));
    }

    [Fact]
    public async Task StartingAScansProcessing_AnswersTheJobAndTheRunner()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var processing = Substitute.For<IWallScanProcessService>();
        processing.StartWithRunnerAsync(default, default, default, default)
            .ReturnsForAnyArgs(new ScanStartOutcome(Guid.NewGuid(), ScanAnswerSeed.Runner()));
        await using var host = await AnswerHost.StartAsync(
            h,
            services => services.AddSingleton(processing).AddWallScanRateLimit(),
            app => app.MapWallScanProcessing());

        await host.AnswersAsDescribedAsync("POST", $"/api/walls/{h.WallId}/scans/{Id}/process");
    }

    [Fact]
    public async Task TheAppsReadsOfAWallsScans_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var modes = Substitute.For<IWallUpdateModeService>();
        modes.GetAsync(default).ReturnsForAnyArgs(new WallUpdateModeView(WallUpdateMode.Scan, true));
        var scans = Substitute.For<IWallScanService>();
        scans.ListAsync(default, default).ReturnsForAnyArgs([ScanAnswerSeed.Summary(Id)]);
        scans.MayDeleteAsync(default).ReturnsForAnyArgs(true);
        var processing = Substitute.For<IWallScanProcessService>();
        processing.MayProcessAsync(default, default).ReturnsForAnyArgs(true);
        processing.GetInfoAsync(default, default, default).ReturnsForAnyArgs(ScanAnswerSeed.Process(Id));
        await using var host = await AnswerHost.StartAsync(
            h, services => services.AddSingleton(modes).AddSingleton(scans).AddSingleton(processing));
        var wall = $"/api/v1/walls/{h.WallId}";

        await host.AnswersAsDescribedAsync("GET", $"{wall}/scan-mode");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/scans/{Id}/process");
    }

    [Fact]
    public async Task AWallsScanImagery_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var view = Substitute.For<IScanViewService>();
        view.GetAsync(default, default).ReturnsForAnyArgs(ScanAnswerSeed.View(h.WallId));
        await using var host = await AnswerHost.StartAsync(
            h,
            services => services.AddSingleton(view)
                .AddHttpContextAccessor()
                .AddSingleton<IAuthorizationHandler, WallGalleryImageHandler>()
                .AddSingleton(new AnonymousReadRateLimiter()),
            app => app.MapScanView());

        await host.AnswersAsDescribedAsync("GET", $"/api/walls/{h.WallId}/scan-view");
    }
}
