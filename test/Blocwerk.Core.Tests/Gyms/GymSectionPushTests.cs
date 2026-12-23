// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What a push from a gym's section tells about whoever wrote there: no more, and no less, than the section's page.</summary>
public sealed class GymSectionPushTests
{
    [Theory]
    [InlineData(true, false, "Someone", false)]
    [InlineData(true, true, "Clara Stein", true)]
    [InlineData(false, false, "Clara Stein", true)]
    public async Task APush_NamesInASectionOnlyWhoShares_AndOnAWallEverybody(bool section, bool shares, string expected, bool clip)
    {
        using var h = new WallTestHarness();
        var (w, clara) = await WorldAsync(h, shares);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId && !section).ExecuteUpdateAsync(s => s.SetProperty(x => x.Kind, WallKind.Board));
        }

        var sent = await PushedAsync(h, w, clara);

        Assert.Contains($"{expected} commented", sent[0], StringComparison.Ordinal);
        Assert.Contains("Someone voted", sent[^1], StringComparison.Ordinal);

        // Each opens the boulder: in a section on the gym's page, since the section is no wall one could open.
        var page = section ? $"/gyms/{w.GymId}/boulders/" : "/walls/";
        Assert.All(sent, p => Assert.Contains($"\"url\":\"{page}", p, StringComparison.Ordinal));

        // No push about a clip the section does not show.
        Assert.Equal(clip ? 3 : 2, sent.Count);
        Assert.Equal(clip, sent.Any(p => p.Contains($"{expected} added a beta video", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task ABlock_StopsThePushOnlyOfWhoShares_AMissingOneWouldTellWhoseTheMadeUpNameIs(bool shares, int expected)
    {
        using var h = new WallTestHarness();
        var (w, clara) = await WorldAsync(h, shares);
        await using (var db = h.CreateContext())
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = w.Owner.Id, BlockedId = clara.Id });
            await db.SaveChangesAsync();
        }

        // The vote never has a name, so it is sent either way.
        Assert.Equal(expected, (await PushedAsync(h, w, clara)).Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhoStoppedSharingOrAnsweredNothing_IsShownNowhere_SoNoPushSpeaksOfThem(bool stopped)
    {
        using var h = new WallTestHarness();
        var (w, clara) = await WorldAsync(h, shares: false);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == clara.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharedInfoInGymsBefore, stopped).SetProperty(u => u.HiddenInGyms, !stopped));
        }

        Assert.Contains("Someone voted", Assert.Single(await PushedAsync(h, w, clara)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReportFromASection_LeadsToTheGym_NotToAWallThatIsNone()
    {
        using var h = new WallTestHarness();
        var (w, _) = await WorldAsync(h, shares: false);

        var sent = Assert.Single(await SentAsync(h, push => push.NotifyContentReportedAsync(w.SectionId, [w.Owner.Id], [])));

        Assert.Contains($"/gyms/{w.GymId}", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("/walls/", sent, StringComparison.Ordinal);
    }

    // The gym's owner added the boulder and set it, and has a browser that takes pushes.
    private static async Task<(SectionWorld World, User Clara)> WorldAsync(WallTestHarness h, bool shares)
    {
        var w = await SectionKit.WorldAsync(h);
        var clara = await GymSectionNamesTests.PersonAsync(h, "Clara Stein", shares);
        await using var db = h.CreateContext();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedByUserId, w.Owner.Id));
        db.BoulderSetters.Add(new BoulderSetter { BoulderId = w.BoulderId, UserId = w.Owner.Id });
        db.PushSubscriptions.Add(new PushSubscription { UserId = w.Owner.Id, Endpoint = "https://push.test/1", P256dh = "k", Auth = "a" });
        await db.SaveChangesAsync();
        return (w, clara);
    }

    // A comment, a clip and a vote by the person.
    private static Task<List<string>> PushedAsync(WallTestHarness h, SectionWorld w, User who) => SentAsync(h, async push =>
    {
        await push.NotifyCommentAsync(w.BoulderId, who.Id);
        await push.NotifyBetaAsync(w.BoulderId, who.Id);
        await push.NotifyBetaAsync(w.BoulderId, who.Id, converted: true);
        await push.NotifyGradeProposalAsync(w.BoulderId, who.Id, "6B");
    });

    internal static async Task<List<string>> SentAsync(WallTestHarness h, Func<PushNotificationService, Task> notify)
    {
        var queue = new PushSendQueue();
        var vapid = new VapidOptions { Subject = "mailto:a@b.c", PublicKey = "pub", PrivateKey = "priv" };
        var push = new PushNotificationService(
            h.RootContextFactory, queue, vapid, new ApnsSendQueue(), new ApnsOptions(), NullLogger<PushNotificationService>.Instance);
        await notify(push);

        var sent = new List<string>();
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        try
        {
            await foreach (var job in queue.ReadAllAsync(stop.Token))
            {
                sent.Add(job.PayloadJson);
            }
        }
        catch (OperationCanceledException)
        {
            // Everything queued has been read.
        }

        return sent;
    }
}
