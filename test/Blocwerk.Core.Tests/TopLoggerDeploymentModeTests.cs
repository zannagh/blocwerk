// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.TopLogger;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The import's deployment flag (<c>TopLogger:Mode</c>): off (the default), on, or on for listed users only. Where it
/// refuses an account there is no profile tab, and neither a pasted token pair nor a stored connection reaches TopLogger,
/// while a stored connection can still be removed.
/// </summary>
public class TopLoggerDeploymentModeTests
{
    private static readonly Guid Listed = Guid.Parse("3f2b8c1e-5a47-4d0b-9c1a-2e6f7b8d9a10");
    private static readonly Guid Other = Guid.Parse("00000000-0000-0000-0000-000000000002");

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("off", false, false)]
    [InlineData("on", true, true)]
    [InlineData("listed", true, false)]
    public void TheConfiguredModeDecidesWhoIsOfferedTheImport(string? mode, bool listed, bool other)
    {
        var settings = Bind(mode, $" {Listed} ,");

        Assert.Equal(listed, settings.Allows(Listed));
        Assert.Equal(other, settings.Allows(Other));
        Assert.Equal(listed, ProfileTabs.For(settings.Allows(Listed)).Contains(ProfileTab.TopLogger));
        Assert.Equal(other ? ProfileTab.TopLogger : null, ProfileTabs.Parse("toplogger", ProfileTabs.For(settings.Allows(Other))));
    }

    [Fact]
    public void AnEntryThatIsNotAUserIdIsRefused() =>
        Assert.Throws<InvalidOperationException>(() => Bind("listed", "someone@example.com").ListedUsers);

    [Theory]
    [InlineData("off")]
    [InlineData("listed")]
    public async Task ARefusedAccountNeverReachesTopLogger(string mode)
    {
        using var harness = new WallTestHarness();
        await harness.SeedWallAsync();
        await SeedConnectionAsync(harness);

        var apiClient = Substitute.For<ITopLoggerApiClient>();
        var tokenStore = Substitute.For<ITopLoggerTokenStore>();
        var service = Service(harness, Bind(mode, Listed.ToString()), apiClient, tokenStore);

        Assert.False((await service.ConnectAsync(harness.Owner.Id, "access", "refresh")).Success);
        Assert.False((await service.SyncAsync(harness.Owner.Id)).Success);
        Assert.Equal(TopLoggerStatus.Disconnected, await service.GetStatusAsync(harness.Owner.Id));

        Assert.Empty(apiClient.ReceivedCalls());
        Assert.Empty(tokenStore.ReceivedCalls());
    }

    [Theory]
    [InlineData("TopLogger:Mode", "sometimes")]
    [InlineData("TopLogger:Users", "someone@example.com")]
    public void ABadModeOrUserIdStopsTheStart(string key, string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { [key] = value });

        Assert.Throws<InvalidOperationException>(() => builder.ConfigureCoreServices(out _));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task WithTheImportOff_DisconnectStillRemovesTheTokensAndTheChosenAscents(bool deleteAscents, int left)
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

    private static TopLoggerSettings Bind(string? mode, string users) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TOPLOGGER:MODE"] = mode,
                ["TOPLOGGER:USERS"] = users,
            })
            .Build()
            .GetSection("TopLogger")
            .Get<TopLoggerSettings>()!;
}
