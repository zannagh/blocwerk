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
}
