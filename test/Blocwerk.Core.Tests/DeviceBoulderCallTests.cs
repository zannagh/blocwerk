// <copyright file="DeviceBoulderCallTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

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
}
