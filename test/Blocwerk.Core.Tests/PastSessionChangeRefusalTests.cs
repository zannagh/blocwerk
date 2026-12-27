// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using static Blocwerk.Core.Tests.LogMoveKit;
using static Blocwerk.Core.Tests.PastChangeKit;

namespace Blocwerk.Core.Tests;

/// <summary>What refuses changing a past session's day or length, before anything moves.</summary>
public sealed class PastSessionChangeRefusalTests
{
    [Fact]
    public async Task ASessionRecordedLive_IsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var session = await SessionAsync(h, Day, TimeSpan.FromHours(2), addedAfterwards: false);

        await RefusedAsync(h, session, PastSessionChangeService.RecordedMessage);
    }

    [Fact]
    public async Task AnEntryWithHealthTimes_IsRefused()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);
        await ChangeActivityAsync(h, session.ActivityId!.Value, a => (a.HealthStart, a.HealthEnd) = (Day, Day.AddHours(2)));

        await RefusedAsync(h, session, PastSessionChangeService.HealthMessage);
    }

    [Theory]
    [InlineData("second session")]
    [InlineData("hangboard")]
    [InlineData("pull-ups")]
    [InlineData("import")]
    [InlineData("climb at another place")]
    [InlineData("climb before the start")]
    [InlineData("climb after the end")]
    public async Task AnEntryThatHoldsMore_IsRefused_AndNothingMoves(string what)
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var (session, _) = await PastAsync(h, boulder, 10);
        var (user, entry) = (h.Owner.Id, session.ActivityId!.Value);
        await AddAsync(h, what switch
        {
            "second session" => new ClimbingSession { UserId = user, StartedAt = Day, EndedAt = Day.AddHours(1), ActivityId = entry, AddedAfterwards = true },
            "hangboard" => new HangboardSession { UserId = user, Timestamp = Day.AddMinutes(20), ActivityId = entry },
            "pull-ups" => new PullupSession { UserId = user, Repetitions = 5, Sets = 3, Timestamp = Day.AddMinutes(20), ActivityId = entry },
            "import" => new ExternalAscent
            {
                UserId = user, ExternalId = "t", ClimbName = "Blue", MappedGrade = "6A", Type = AttemptType.Send, LoggedAt = Day.AddMinutes(20), ActivityId = entry,
            },
            "climb at another place" => new GymAscent { UserId = user, WithoutGym = true, Grade = "6A", Type = AttemptType.Send, LoggedAt = Day.AddMinutes(20), ActivityId = entry },
            _ => new Attempt
            {
                UserId = user, BoulderId = boulder, ActivityId = entry, Type = AttemptType.Send,
                Timestamp = what == "climb before the start" ? Day.AddMinutes(-5) : Day.AddMinutes(125), TimeIsWallClock = false,
            },
        });

        await RefusedAsync(h, session, PastSessionContents.HoldsMoreMessage);
        Assert.Contains(Day.AddMinutes(10), await TickTimesAsync(h, entry));
    }

    [Theory]
    [InlineData("future", SessionService.PastEndMessage)]
    [InlineData("before 2000", SessionService.PastStartMessage)]
    [InlineData("too short", SessionService.PastLengthMessage)]
    public async Task ATimeAPastSessionCannotHave_IsRefused(string what, string message)
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);
        var (start, minutes) = what switch
        {
            "future" => (DateTimeOffset.UtcNow.AddMinutes(-30), 120),
            "before 2000" => (new DateTimeOffset(1999, 12, 31, 10, 0, 0, TimeSpan.Zero), 60),
            _ => (To, 5),
        };

        await RefusedAsync(h, session, message, start, minutes);
    }

    [Fact]
    public async Task AnOwnSessionAtTheSamePlaceThen_IsRefused()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);
        await SessionAsync(h, To.AddMinutes(60), TimeSpan.FromHours(1), addedAfterwards: false);

        await RefusedAsync(h, session, "You already have a session at Test Wall then.");
    }

    [Fact]
    public async Task AnOwnSessionAtAnotherPlaceThen_IsAllowed()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);
        await AddAsync(h, new ClimbingSession { UserId = h.Owner.Id, StartedAt = To, EndedAt = To.AddHours(1), AddedAfterwards = true });

        Assert.NotNull(await Changes(h, h.Owner).ChangeAsync(session.Id, To, 90));
    }

    [Fact]
    public async Task ABoulderNotYetMadeOnTheNewDay_IsRefused()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var (session, _) = await PastAsync(h, boulder, 10);
        await using (var db = h.CreateContext())
        {
            (await db.Boulders.FindAsync(boulder))!.CreatedAt = Day.AddDays(-1);
            await db.SaveChangesAsync();
        }

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => Changes(h, h.Owner).ChangeAsync(session.Id, To, 90));

        Assert.StartsWith("1 of your climbs is on a boulder that was not there on ", refusal.Message, StringComparison.Ordinal);
    }

    private static async Task RefusedAsync(WallTestHarness h, ClimbingSession session, string message, DateTimeOffset? start = null, int minutes = 90)
    {
        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => Changes(h, h.Owner).ChangeAsync(session.Id, start ?? To, minutes));
        Assert.Equal(message, refusal.Message);
        var stored = await StoredAsync(h, session.Id);
        Assert.Equal((session.StartedAt, session.EndedAt), (stored.StartedAt, stored.EndedAt));
    }
}
