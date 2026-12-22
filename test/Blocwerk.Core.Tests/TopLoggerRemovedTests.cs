// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.TopLogger;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The TopLogger import is gone: neither a pasted token pair nor a stored connection reaches TopLogger any more, and the
/// profile offers only to remove a stored connection, with or without the climbs it brought.
/// </summary>
public class TopLoggerRemovedTests
{
    [Fact]
    public void TheProfileTab_IsThereOnlyWhileAConnectionIsStored()
    {
        Assert.Null(ProfileTabs.Parse("toplogger", ProfileTabs.For(topLoggerStored: false)));
        Assert.Equal(ProfileTab.TopLogger, ProfileTabs.Parse("toplogger", ProfileTabs.For(topLoggerStored: true)));
    }

    [Fact]
    public async Task NobodyReachesTopLogger()
    {
        using var harness = new WallTestHarness();
        await harness.SeedWallAsync();
        await SeedConnectionAsync(harness);

        var apiClient = Substitute.For<ITopLoggerApiClient>();
        var tokenStore = Substitute.For<ITopLoggerTokenStore>();
        var service = Service(harness, new TopLoggerSettings(), apiClient, tokenStore);

        Assert.False((await service.ConnectAsync(harness.Owner.Id, "access", "refresh")).Success);
        Assert.False((await service.SyncAsync(harness.Owner.Id)).Success);
        Assert.Equal(TopLoggerStatus.Disconnected, await service.GetStatusAsync(harness.Owner.Id));

        Assert.Empty(apiClient.ReceivedCalls());
        Assert.Empty(tokenStore.ReceivedCalls());
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task RemovingTheConnection_RemovesTheTokensAndTheChosenAscents(bool deleteAscents, int left)
    {
        using var harness = new WallTestHarness();
        await harness.SeedWallAsync();
        await SeedConnectionAsync(harness);
        await using (var db = harness.CreateContext())
        {
            db.ExternalAscents.Add(new ExternalAscent
            {
                UserId = harness.Owner.Id,
                Source = ExternalSource.TopLogger,
                ExternalId = "tl-1",
                ClimbName = "Imported",
                LoggedAt = DateTimeOffset.UtcNow.AddDays(-4),
            });
            await db.SaveChangesAsync();
        }

        var service = Service(harness, new TopLoggerSettings());
        Assert.True(await service.HasConnectionAsync(harness.Owner.Id));

        await service.DisconnectAsync(harness.Owner.Id, deleteAscents);

        Assert.False(await service.HasConnectionAsync(harness.Owner.Id));
        await using var after = harness.CreateContext();
        Assert.Empty(await after.TopLoggerConnections.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(left, await after.ExternalAscents.IgnoreQueryFilters().CountAsync());
    }

    private static TopLoggerImportService Service(
        WallTestHarness harness,
        TopLoggerSettings settings,
        ITopLoggerApiClient? apiClient = null,
        ITopLoggerTokenStore? tokenStore = null) =>
        new(
            harness.DbContextFactory,
            apiClient ?? Substitute.For<ITopLoggerApiClient>(),
            tokenStore ?? Substitute.For<ITopLoggerTokenStore>(),
            NullLogger<TopLoggerImportService>.Instance,
            settings);

    private static async Task SeedConnectionAsync(WallTestHarness harness)
    {
        await using var db = harness.CreateContext();
        db.TopLoggerConnections.Add(new TopLoggerConnection
        {
            UserId = harness.Owner.Id,
            AccessTokenProtected = "cipher-access",
            RefreshTokenProtected = "cipher-refresh",
            LastSyncAt = DateTimeOffset.UtcNow.AddDays(-3),
        });
        await db.SaveChangesAsync();
    }
}
