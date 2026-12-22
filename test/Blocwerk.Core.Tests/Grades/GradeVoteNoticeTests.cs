// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>What the setters are told about votes: that somebody disagrees, not who, and once a day per person.</summary>
public sealed class GradeVoteNoticeTests
{
    [Fact]
    public async Task TheNotice_NamesNobody_AndComesOncePerPersonAndDay_AndFeltRightIsSilent()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A", ["6B"]);
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        var twice = await s.ClimberAsync("twice", laps: 2);
        await using (var db = h.CreateContext())
        {
            db.PushSubscriptions.Add(new PushSubscription { UserId = s.Setter.Id, Endpoint = "https://push.test/1", P256dh = "k", Auth = "a" });
            await db.SaveChangesAsync();
        }

        var queue = new PushSendQueue();
        var vapid = new VapidOptions { Subject = "mailto:a@b.c", PublicKey = "pub", PrivateKey = "priv" };
        var push = new PushNotificationService(
            h.RootContextFactory, queue, vapid, new ApnsSendQueue(), new ApnsOptions(), NullLogger<PushNotificationService>.Instance);

        await s.As(anna, push).CastAsync(s.BoulderId, 1, "6A", seen: null);
        await s.As(anna, push).CastAsync(s.BoulderId, 1, "6B", seen: null);
        await s.As(anna, push).CastAsync(s.BoulderId, 1, "6B+", seen: null);
        await s.As(ben, push).CastAsync(s.BoulderId, 1, "6A+", seen: null);

        await s.As(twice, push).CastAsync(s.BoulderId, 2, "6C", seen: null);

        var sent = await SentAsync(queue);
        Assert.Equal(3, sent.Count);
        Assert.Contains("Someone would grade Slab King 6B.", sent[0], StringComparison.Ordinal);
        Assert.Contains("Someone would grade 2 laps of Slab King 6C.", sent[2], StringComparison.Ordinal);
        Assert.DoesNotContain(sent, json => json.Contains(anna.Name, StringComparison.Ordinal));
    }

    private static async Task<List<string>> SentAsync(PushSendQueue queue)
    {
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
