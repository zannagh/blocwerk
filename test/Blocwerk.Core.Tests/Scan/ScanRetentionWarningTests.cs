// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Capture.Retention;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Blocwerk.Web.Components.Pages.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The warning before an unprocessed scan goes, and what keeps retention from deleting without one.</summary>
public class ScanRetentionWarningTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task TheWarningIsSentOnce_ThreeDaysAhead()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        await s.ReceiveAsync();
        var push = Substitute.For<IPushNotificationService>();
        var clock = new MutableTestClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(20));
        var retention = Retention(h, s, clock, push);

        await retention.RunAsync(None);
        clock.Advance(TimeSpan.FromDays(1));
        await retention.RunAsync(None);

        await push.Received(1).NotifyScanExpiringAsync(h.WallId, TimeSpan.FromDays(3));
    }

    [Fact]
    public async Task AWarningThatFails_IsNotCounted_AndNothingIsDeleted()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var scanId = (await s.ReceiveAsync()).ScanId!.Value;
        var push = Substitute.For<IPushNotificationService>();
        push.NotifyScanExpiringAsync(default, default).ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("push down")));
        var clock = new MutableTestClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(20));
        var retention = Retention(h, s, clock, push);

        await retention.RunAsync(None);
        clock.Advance(TimeSpan.FromDays(30));
        await retention.RunAsync(None);

        Assert.Null(ScanRawFiles.WarnedAt(s.Storage, scanId));
        Assert.True(ScanRawFiles.Size(s.Storage, scanId) > 0);
        await push.ReceivedWithAnyArgs(2).NotifyScanExpiringAsync(default, default);
    }

    [Fact]
    public async Task TheRealNotice_ReachesAnOwnerWhoOptedOutOfThe3DNotices()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using (var db = h.CreateContext())
        {
            (await db.Users.FirstAsync(u => u.Id == h.Owner.Id)).DisabledNotifications = NotificationType.WallModelReady;
            db.PushSubscriptions.Add(new PushSubscription { UserId = h.Owner.Id, Endpoint = "https://push.test/1", P256dh = "p", Auth = "a" });
            await db.SaveChangesAsync();
        }

        var queue = new PushSendQueue();
        var vapid = new VapidOptions { Subject = "mailto:a@b.c", PublicKey = "pub", PrivateKey = "priv" };
        var push = new PushNotificationService(h.RootContextFactory, queue, vapid, new ApnsSendQueue(), new ApnsOptions(), NullLogger<PushNotificationService>.Instance);

        await push.NotifyScanExpiringAsync(h.WallId, TimeSpan.FromDays(3));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var sends = queue.ReadAllAsync(timeout.Token).GetAsyncEnumerator();
        Assert.True(await sends.MoveNextAsync());
        Assert.Contains("deleted in 3 days", sends.Current.PayloadJson);
    }

    [Fact]
    public async Task AFailedRun_RestartsTheClock_AndNeedsANewWarning()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var scanId = (await s.ReceiveAsync()).ScanId!.Value;
        var clock = new MutableTestClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(12));
        var retention = Retention(h, s, clock);
        await retention.RunAsync(None);
        Assert.NotNull(Assert.Single(await retention.PlanAsync(None)).WarnedAt);

        var failedAt = clock.GetUtcNow() + TimeSpan.FromDays(1);
        await using (var db = h.CreateContext())
        {
            await db.WallCaptures.IgnoreQueryFilters().Where(c => c.Id == scanId).ExecuteUpdateAsync(
                x => x.SetProperty(c => c.Status, WallCaptureStatus.ProcessingFailed).SetProperty(c => c.UpdatedAt, failedAt));
        }

        clock.Advance(TimeSpan.FromDays(5));
        Assert.Equal(0, (await retention.RunAsync(None)).Count);
        var item = Assert.Single(await retention.PlanAsync(None));
        Assert.Null(item.WarnedAt);
        Assert.Equal(failedAt + TimeSpan.FromDays(14), item.DeletesAt);
    }

    [Fact]
    public async Task AnInterruptedDelete_IsFinishedByTheNextRun_AndOnlyThenSaysDeleted()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var scanId = (await s.ReceiveAsync()).ScanId!.Value;
        await using (var db = h.CreateContext())
        {
            // With a point cloud only the raw files go, so the row stays to be looked at.
            (await db.WallScans.IgnoreQueryFilters().FirstAsync(x => x.CaptureId == scanId)).PointCloudPath = ScanStorage.PointCloudFile;
            await db.SaveChangesAsync();
        }

        var clock = new MutableTestClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(20));
        var retention = Retention(h, s, clock);
        await retention.RunAsync(None);
        clock.Advance(TimeSpan.FromDays(4));
        var deletes = 0;
        retention.DeleteEntry = entry =>
        {
            if (++deletes > 1)
            {
                throw new IOException("the process died here");
            }

            ScanRawFiles.DeleteEntry(entry);
        };

        await retention.RunAsync(None);

        Assert.True(ScanRawFiles.Size(s.Storage, scanId) > 0);
        var half = Assert.Single(await s.Service.ListAsync(h.WallId, None));
        Assert.Null(half.RawRemovedAt);
        Assert.True(half.RawRemoving);
        Assert.True(Assert.Single(await retention.PlanAsync(None)).Resumes);

        retention.DeleteEntry = ScanRawFiles.DeleteEntry;
        Assert.Equal(1, (await retention.RunAsync(None)).Count);

        Assert.Equal(0, ScanRawFiles.Size(s.Storage, scanId));
        var done = Assert.Single(await s.Service.ListAsync(h.WallId, None));
        Assert.NotNull(done.RawRemovedAt);
        Assert.False(done.RawRemoving);
        Assert.Empty(await retention.PlanAsync(None));
    }

    [Fact]
    public async Task AnUnreadableScan_IsSkipped_NotTheOthers()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var broken = (await s.ReceiveAsync()).ScanId!.Value;
        var fine = (await s.ReceiveAsync()).ScanId!.Value;
        var retention = Retention(h, s, TimeProvider.System);
        retention.RawSize = (storage, id) => id == broken ? throw new UnauthorizedAccessException() : ScanRawFiles.Size(storage, id);

        Assert.Equal(fine, Assert.Single(await retention.PlanAsync(None)).ScanId);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("nonsense", true)]
    [InlineData("false", false)]
    public void DeletingIsOffUnlessSwitchedOn(string? value, bool dryRun)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:Scan:RetentionDryRun"] = value })
            .Build();

        Assert.Equal(dryRun, ScanRetentionOptions.Bind(configuration).DryRun);
        Assert.True(new ScanRetentionOptions().DryRun);
    }

    /// <summary>The panel checks nothing itself: it is no page of its own and sits only on the AppAdmin dashboard.</summary>
    [Fact]
    public void TheAdminPanel_IsReachableThroughTheAppAdminPageOnly()
    {
        Assert.Empty(typeof(ScanRetentionPanel).GetCustomAttributes(typeof(RouteAttribute), true));
        var policy = Assert.Single(typeof(Dashboard).GetCustomAttributes(typeof(AuthorizeAttribute), true));
        Assert.Equal(BlocwerkPolicies.AppAdmin, ((AuthorizeAttribute)policy).Policy);

        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        var users = Directory.EnumerateFiles(Path.Combine(root, "src", "Blocwerk.Web"), "*.razor", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("<ScanRetentionPanel"))
            .Select(Path.GetFileName);
        Assert.Equal(["Dashboard.razor"], users);
    }

    private static ScanRetention Retention(WallTestHarness h, ScanScenario s, TimeProvider clock, IPushNotificationService? push = null) =>
        new(h.RootContextFactory, s.Files, new ScanRetentionOptions { DryRun = false }, NullLogger<ScanRetention>.Instance, push, clock);
}
