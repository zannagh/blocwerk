// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.TopLogger;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The TopLogger import is gone: neither a pasted token pair nor a stored connection reaches TopLogger any more, and the
/// profile offers only to remove what it stored: the connection, the climbs it brought, or both.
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
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task ThePersonRemovesWhatIsStored_AlsoClimbsWithoutAConnection(bool connected, bool deleteClimbs)
    {
        using var harness = new WallTestHarness();
        await harness.SeedWallAsync();
        if (connected)
        {
            await SeedConnectionAsync(harness);
        }

        await SeedClimbsAsync(harness);
        var service = new StoredTopLoggerService(harness.DbContextFactory, NullLogger<StoredTopLoggerService>.Instance);
        Assert.Equal(new StoredTopLoggerData(connected, 2), await service.GetAsync(harness.Owner.Id));

        await service.RemoveAsync(harness.Owner.Id, deleteClimbs);

        var left = await service.GetAsync(harness.Owner.Id);
        Assert.Equal((new StoredTopLoggerData(false, deleteClimbs ? 0 : 2), !deleteClimbs), (left, left.Any));
        await using var after = harness.CreateContext();
        Assert.Empty(await after.TopLoggerConnections.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(!deleteClimbs, await after.DeletedExternalAscents.AnyAsync());
        Assert.Equal(!deleteClimbs, await after.UserGradeMappings.AnyAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AKiosk_IsRefused(bool deleteClimbs)
    {
        using var harness = new WallTestHarness();
        await harness.SeedWallAsync();
        await SeedConnectionAsync(harness);
        await SeedClimbsAsync(harness);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var service = new StoredTopLoggerService(harness.DbContextFactory, NullLogger<StoredTopLoggerService>.Instance, kiosk);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.RemoveAsync(harness.Owner.Id, deleteClimbs));

        Assert.Equal(new StoredTopLoggerData(true, 2), await service.GetAsync(harness.Owner.Id));
    }

    [Theory]
    [InlineData(true, 0, "Remove connection", null)]
    [InlineData(true, 12, "Remove connection", "12 imported climbs")]
    [InlineData(false, 1, "Delete imported climbs", "1 imported climb.")]
    public async Task TheScreen_SaysHowManyClimbsAreStored_AndOffersWhatThereIsToRemove(bool connected, int climbs, string button, string? count)
    {
        using var harness = new WallTestHarness();
        await using var services = new ServiceCollection()
            .AddSingleton(new StoredTopLoggerService(harness.DbContextFactory, NullLogger<StoredTopLoggerService>.Instance))
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(ProfileTopLoggerOff.ViewerId)] = harness.Owner.Id,
            [nameof(ProfileTopLoggerOff.Stored)] = new StoredTopLoggerData(connected, climbs),
        });

        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<ProfileTopLoggerOff>(parameters)).ToHtmlString());

        Assert.Contains(button, html, StringComparison.Ordinal);
        Assert.Equal(connected, html.Contains("Your stored connection", StringComparison.Ordinal));
        Assert.DoesNotContain(".Your", html, StringComparison.Ordinal);
        Assert.Equal(count is not null, html.Contains("Still stored", StringComparison.Ordinal));
        Assert.Contains(count ?? "no longer imports", html, StringComparison.Ordinal);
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

    private static async Task SeedClimbsAsync(WallTestHarness harness)
    {
        await using var db = harness.CreateContext();
        db.ExternalAscents.AddRange(new[] { "tl-1", "tl-2" }.Select(id => new ExternalAscent
        {
            UserId = harness.Owner.Id,
            Source = ExternalSource.TopLogger,
            ExternalId = id,
            ClimbName = "Imported",
            LoggedAt = DateTimeOffset.UtcNow.AddDays(-4),
        }));
        db.DeletedExternalAscents.Add(new DeletedExternalAscent { UserId = harness.Owner.Id, ExternalId = "tl-3" });
        db.UserGradeMappings.Add(new UserGradeMapping { UserId = harness.Owner.Id, RawGradeKey = "red", FontGrade = "6B" });
        await db.SaveChangesAsync();
    }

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
