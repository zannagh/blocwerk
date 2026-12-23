// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;

namespace Blocwerk.Core.Tests.Apns;

/// <summary>The notices about a new wall's first scan: to the wall's admins and to who started it, each person once.</summary>
public sealed class ApnsFirstScanTests
{
    [Theory]
    [InlineData(3, "3 holds found, nobody has checked them yet. Delete what is not a hold.")]
    [InlineData(1, "1 hold found, nobody has checked it yet. Delete it if it is not a hold.")]
    public Task ALiveWall_SaysThatItsHoldsAreUnchecked_AndOpensTheWall(int holds, string words) =>
        AssertSentAsync((push, wall, by) => push.NotifyFirstScanLiveAsync(wall, by), words, string.Empty, holds);

    [Theory]
    [InlineData(ScanAskKind.Choose, "Choose in the app what belongs to the wall.")]
    [InlineData(ScanAskKind.Check, "Check its 3D model in the app, or scan again.")]
    [InlineData(ScanAskKind.Confirm, "is ready. Check it and confirm it in the app.")]
    public async Task AModelThatWaits_SaysWhatToDo_ToTheWallsAdmins(ScanAskKind ask, string words)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var tokens = await ApnsFanOutTests.GiveTokensAsync(h, h.Owner, member);
        var queue = new ApnsSendQueue();

        await ApnsFanOutTests.Service(h, queue).NotifyWallModelProposedAsync(h.WallId, ask);

        var job = Assert.Single(await ApnsFanOutTests.DrainAsync(queue));
        Assert.Equal(tokens[0], job.Token);
        Assert.Contains(words, job.PayloadJson, StringComparison.Ordinal);
    }

    [Fact]
    public Task AScanThatFailed_SaysSo_AndOpensTheWall() =>
        AssertSentAsync((push, wall, by) => push.NotifyFirstScanFailedAsync(wall, by), "could not be put on the wall. Open the wall to see why.", string.Empty);

    [Fact]
    public Task AnUpdateThatWaitsInstead_AlsoReachesWhoStartedIt() =>
        AssertSentAsync((push, wall, by) => push.NotifyWallUpdateReadyAsync(wall, by), "is ready", "/update");

    private static async Task AssertSentAsync(Func<IPushNotificationService, Guid, Guid, Task> send, string words, string page, int holds = 0)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holds);
        var admin = await h.AddMemberAsync("admin@test", WallRole.Admin);

        // A plain member stands in for a site admin: not among the wall's admins, but the one who started it.
        var starter = await h.AddMemberAsync("starter@test", WallRole.Member);
        var other = await h.AddMemberAsync("other@test", WallRole.Member);
        var tokens = await ApnsFanOutTests.GiveTokensAsync(h, h.Owner, admin, starter, other);
        var queue = new ApnsSendQueue();

        await send(ApnsFanOutTests.Service(h, queue), h.WallId, starter.Id);
        var jobs = await ApnsFanOutTests.DrainAsync(queue);
        await send(ApnsFanOutTests.Service(h, queue), h.WallId, h.Owner.Id);
        var byTheOwner = await ApnsFanOutTests.DrainAsync(queue);

        Assert.Equal(tokens.Take(3).Order(), jobs.Select(j => j.Token).Order());
        Assert.Equal(tokens.Take(2).Order(), byTheOwner.Select(j => j.Token).Order());
        using var payload = JsonDocument.Parse(jobs[0].PayloadJson);
        Assert.Contains(words, payload.RootElement.ToString());
        Assert.Equal($"/walls/{h.WallId}{page}", payload.RootElement.GetProperty("url").GetString());
    }
}
