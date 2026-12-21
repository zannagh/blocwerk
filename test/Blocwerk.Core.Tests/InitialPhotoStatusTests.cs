// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

public sealed class InitialPhotoStatusTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshesFromDatabaseWithoutLocalJob(bool completedBeforeMount)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(0);
        await using var db = h.CreateContext();
        var panel = new WallPanel { WallId = h.WallId, Generation = 0, Photo = [1], PendingDetectionRevision = 0 };
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        using var workerJobs = new HoldSearchJobs();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        workerJobs.TryStart(h.WallId, async (_, ct) =>
        {
            await release.Task.WaitAsync(ct);
            panel.PendingDetectionRevision = null;
            await db.SaveChangesAsync(ct);
            committed.SetResult();
            return new HoldProposalRunResult(1, 0, 0, 0, 0, "test");
        }, out _, initialPhoto: true);
        using var viewerJobs = new HoldSearchJobs();
        await using var services = new ServiceCollection().AddLogging()
            .AddSingleton(viewerJobs).AddSingleton<IWallService>(h.WallService)
            .AddSingleton<ICurrentUserService>(h.CurrentUser)
            .AddSingleton<IDbContextFactory<BlocwerkDbContext>>(h.DbContextFactory)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (completedBeforeMount)
        {
            release.SetResult();
            await committed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }

        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(InitialPhotoStatus.WallId)] = h.WallId,
            [nameof(InitialPhotoStatus.Pending)] = true,
            [nameof(InitialPhotoStatus.OnFinished)] = EventCallback.Factory.Create(this, () => refreshed.TrySetResult()),
        });
        var root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<InitialPhotoStatus>(parameters));
        if (!completedBeforeMount)
        {
            var html = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);
            Assert.DoesNotContain("did not finish", html);
            Assert.Contains("Finding and outlining", html);
            Assert.False(refreshed.Task.IsCompleted);
            release.SetResult();
            await committed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }

        await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(6));
        Assert.Null(viewerJobs.Get(h.WallId));
        Assert.Empty((await renderer.Dispatcher.InvokeAsync(root.ToHtmlString)).Trim());
    }
}
