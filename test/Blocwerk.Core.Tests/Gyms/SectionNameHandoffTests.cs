// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;

namespace Blocwerk.Core.Tests.Gyms;

public class SectionNameHandoffTests
{
    private readonly Guid reader = Guid.NewGuid();
    private readonly Guid boulder = Guid.NewGuid();
    private readonly MutableTestClock clock = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void TheTicketWorksOnce()
    {
        var handoff = new SectionNameHandoff(clock);
        var visit = new GuestVisit();
        var ticket = handoff.Keep(reader, boulder, visit);

        Assert.Same(visit, handoff.Take(ticket, reader, boulder));
        Assert.Null(handoff.Take(ticket, reader, boulder));
    }

    [Fact]
    public void AnotherReaderOrBoulderGetsNothing()
    {
        var handoff = new SectionNameHandoff(clock);

        Assert.Null(handoff.Take(handoff.Keep(reader, boulder, new GuestVisit()), Guid.NewGuid(), boulder));
        Assert.Null(handoff.Take(handoff.Keep(reader, boulder, new GuestVisit()), reader, Guid.NewGuid()));
    }

    [Fact]
    public void AnOldTicketGetsNothing()
    {
        var handoff = new SectionNameHandoff(clock);
        var ticket = handoff.Keep(reader, boulder, new GuestVisit());

        clock.Advance(SectionNameHandoff.Kept);

        Assert.Null(handoff.Take(ticket, reader, boulder));
    }

    [Fact]
    public void OnlySoManyWait_AndTheOldestGoesFirst()
    {
        var handoff = new SectionNameHandoff(clock);
        var oldest = handoff.Keep(reader, boulder, new GuestVisit());
        clock.Advance(TimeSpan.FromSeconds(1));

        for (var i = 0; i < SectionNameHandoff.Most; i++)
        {
            handoff.Keep(reader, boulder, new GuestVisit());
        }

        Assert.Equal(SectionNameHandoff.Most, handoff.Waiting);
        Assert.Null(handoff.Take(oldest, reader, boulder));
    }

    [Fact]
    public async Task AnExpiredPage_GoesWithoutAnotherOneComing()
    {
        var timers = new HandTimers();
        var handoff = new SectionNameHandoff(timers);
        handoff.Keep(reader, boulder, new GuestVisit());

        timers.Fire();

        await CircuitCacheFixture.WaitUntilAsync(() => handoff.Waiting == 0);
    }

    // Timers that go off when the test says so.
    private sealed class HandTimers : TimeProvider
    {
        private readonly List<(TimerCallback Callback, object? State)> made = [];

        public void Fire() => made.ForEach(t => t.Callback(t.State));

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            made.Add((callback, state));
            return System.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }
}
