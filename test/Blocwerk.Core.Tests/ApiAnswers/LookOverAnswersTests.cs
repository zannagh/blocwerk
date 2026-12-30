// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.LookOver;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the calls of a wall's look-over answer.</summary>
public sealed class LookOverAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task TheLookOversReadsAndAnswers_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var lookOver = Substitute.For<IWallLookOverService>();
        lookOver.GetStateAsync(default, default).ReturnsForAnyArgs(LookOverAnswerSeed.State());
        lookOver.ListAsync(default, default).ReturnsForAnyArgs([LookOverAnswerSeed.Finding()]);
        lookOver.GetPanelHoldsAsync(default, default, default).ReturnsForAnyArgs([LookOverAnswerSeed.Hold()]);
        var audit = new ApiWriteAudit(new ChangeJournal(h.CreateContext), h.CurrentUser, NullLogger<ApiWriteAudit>.Instance);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(lookOver).AddSingleton(audit));
        var wall = $"/api/walls/{h.WallId}/look-over";

        await host.AnswersAsDescribedAsync("GET", $"/api/v1/walls/{h.WallId}/look-over");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/findings");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/holds?panelId={Id}");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/findings/{Id}/answer", """{"answer":"Settle"}""");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/findings/{Id}/undo");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/finish", """{"leaveOpen":true}""");
    }
}
