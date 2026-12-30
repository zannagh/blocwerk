// <copyright file="DeviceBoulderCallTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Blocwerk.Core.Tests;

/// <summary>What every companion app call on one boulder does with a caller who went away.</summary>
public sealed class DeviceBoulderCallTests
{
    [Fact]
    public async Task ACancelledRequest_IsLeftToTheServer_NotAnsweredAsAFailure()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        using var gone = new CancellationTokenSource();
        await gone.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DeviceBoulderCall.RunAsync(
            h.DbContextFactory, h.CurrentUser, h.BoulderService, h.WallId, Guid.NewGuid(),
            _ => Task.FromResult<IActionResult>(new OkResult()), gone.Token));
    }

    [Fact]
    public async Task ARealErrorInACancelledRequest_IsStillLogged()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Gone", "6A", [new BoulderHoldInput(holds[0].Id)]);
        using var gone = new CancellationTokenSource();
        var failure = new IOException("disk");
        var sink = new ListSink();
        var before = Log.Logger;
        Log.Logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        try
        {
            var result = await DeviceBoulderCall.RunAsync(
                h.DbContextFactory, h.CurrentUser, h.BoulderService, h.WallId, boulder.Id,
                async _ =>
                {
                    await gone.CancelAsync();
                    throw failure;
                },
                gone.Token);

            Assert.Equal(500, Assert.IsType<ObjectResult>(result).StatusCode);
            Assert.Contains(sink.Events.ToArray(), e => e.Level == LogEventLevel.Error && ReferenceEquals(e.Exception, failure));
        }
        finally
        {
            Log.Logger = before;
        }
    }

    // Other tests may write to the static logger while it is this one.
    private sealed class ListSink : ILogEventSink
    {
        public System.Collections.Concurrent.ConcurrentQueue<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }
}
