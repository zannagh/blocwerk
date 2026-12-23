// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A page or an app may still show a model that was dropped, while the scan has made another: a decision that names the
/// model it was made about never falls on the new one. Without a name it is taken as before.
/// </summary>
public sealed class ScanProposalOtherModelTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADecisionAboutTheModelBefore_IsRefused_AndTheNewOneStillWaits(bool confirm)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var (before, now) = await DroppedAndMadeAgainAsync(s);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => DecideAsync(s, confirm, before));

        Assert.NotEqual(before, now);
        Assert.Equal((ScanUploadException.Conflict, WallScanProcessService.OtherModelRefusal), (refused.StatusCode, refused.Message));
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
        await using var db = h.CreateContext();
        Assert.Equal([(now, false)], (await db.WallGeometryModels.IgnoreQueryFilters().Where(m => m.WallId == s.WallId).ToListAsync()).Select(m => (m.Id, m.IsActive)));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ADecisionAboutTheModelThatWaits_OrOneThatNamesNone_Counts(bool confirm, bool named)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var (_, now) = await DroppedAndMadeAgainAsync(s);

        await DecideAsync(s, confirm, named ? now : null);

        Assert.Equal(confirm ? WallCaptureStatus.Imported : WallCaptureStatus.ProcessingFailed, (await s.Scan.CaptureAsync()).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADecisionThatWaitedForTheLock_WhileTheModelWasReplaced_IsRefused(bool confirm)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        var before = (await ProposalAsync(s)).ModelId;
        var locked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holding = CaptureImportLocks.RunAsync(
            s.Scan.ScanId,
            async () =>
            {
                locked.SetResult();
                await release.Task;

                // What dropping and Retry leave behind: the same scan and job, another model.
                await using var db = h.CreateContext();
                var model = await db.WallGeometryModels.IgnoreQueryFilters().SingleAsync(m => m.Id == before);
                db.WallGeometryModels.Remove(model);
                await db.SaveChangesAsync();
                db.WallGeometryModels.Add(new WallGeometryModel
                {
                    WallId = model.WallId, Json = model.Json, SchemaVersion = model.SchemaVersion, Source = model.Source,
                    CreatedByUserId = model.CreatedByUserId, IsActive = false, FrameSource = model.FrameSource,
                });
                await db.SaveChangesAsync();
                return true;
            },
            None);
        await locked.Task;

        var decision = DecideAsync(s, confirm, before);
        release.SetResult();
        await holding;

        Assert.Equal(WallScanProcessService.OtherModelRefusal, (await Assert.ThrowsAsync<ScanUploadException>(() => decision)).Message);
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
    }

    /// <summary>Released apps send no body with a discard.</summary>
    [Theory]
    [InlineData(null, HttpStatusCode.NoContent, false)]
    [InlineData("", HttpStatusCode.NoContent, false)]
    [InlineData("""{"modelId":"5d0d7c0e-5a53-4a6e-9f0c-0d8b0c7f2a11"}""", HttpStatusCode.NoContent, true)]
    [InlineData("""{"model":"5d0d7c0e-5a53-4a6e-9f0c-0d8b0c7f2a11"}""", HttpStatusCode.BadRequest, null)]
    public async Task TheDiscardRoute_TakesNoBody_OrTheModel(string? body, HttpStatusCode status, bool? named)
    {
        var service = Substitute.For<IWallScanProcessService>();
        service.MayProcessAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        await using var app = await StartAsync(service);
        using var client = app.GetTestClient();

        using var content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json");
        var answer = await client.PostAsync($"/api/v1/walls/{Guid.NewGuid()}/scans/{Guid.NewGuid()}/proposed-model/discard", content);

        Assert.Equal(status, answer.StatusCode);
        var sent = service.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IWallScanProcessService.DiscardProposalAsync))
            .Select(c => c.GetArguments()[2] is Guid).ToList();
        Assert.Equal(named is { } n ? [n] : [], sent);
    }

    private static Task DecideAsync(FirstScanScenario s, bool confirm, Guid? modelId) => confirm
        ? s.Scan.Service.ConfirmProposalAsync(s.WallId, s.Scan.ScanId, new ScanModelConfirmation(30, [], modelId), None)
        : s.Scan.Service.DiscardProposalAsync(s.WallId, s.Scan.ScanId, modelId, None);

    private static Task<ScanModelProposal> ProposalAsync(FirstScanScenario s) => s.Scan.Service.GetProposalAsync(s.WallId, s.Scan.ScanId, None);

    private static async Task<(Guid Before, Guid Now)> DroppedAndMadeAgainAsync(FirstScanScenario s)
    {
        await s.ProposeAsync();
        var before = (await ProposalAsync(s)).ModelId;
        await s.Scan.Service.DiscardProposalAsync(s.WallId, s.Scan.ScanId, before, None);
        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, None);
        return (before, (await ProposalAsync(s)).ModelId);
    }

    /// <summary>The real controllers without their sign-in, over a substitute service.</summary>
    private static async Task<WebApplication> StartAsync(IWallScanProcessService service)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(service);
        builder.Services.AddSingleton(_ => new DeviceKeyWriteRateLimiter());
        builder.Services.AddSingleton(Substitute.For<IDbContextFactory<BlocwerkDbContext>>());
        builder.Services.AddSingleton(Substitute.For<ICurrentUserService>());
        builder.Services.AddControllers().AddApplicationPart(typeof(DeviceScanProposalController).Assembly);
        var app = builder.Build();
        app.Use((context, next) =>
        {
            context.User = DeviceKeyTestPrincipals.Device();
            return next();
        });
        app.MapControllers().Add(e =>
        {
            foreach (var guard in e.Metadata.Where(m => m is Microsoft.AspNetCore.Authorization.IAuthorizeData).ToList())
            {
                e.Metadata.Remove(guard);
            }
        });
        await app.StartAsync();
        return app;
    }
}
