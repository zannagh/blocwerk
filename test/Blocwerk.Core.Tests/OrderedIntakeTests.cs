// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Threading.Channels;
using Blocwerk.Core.Jobs.Priority;

namespace Blocwerk.Core.Tests;

/// <summary>The in-memory queues (captures, wall updates) take what is waiting in queue order.</summary>
public class OrderedIntakeTests
{
    [Fact]
    public async Task TheFirstPlaceGoesNext_AndEqualPlacesKeepTheirArrivalOrder()
    {
        var channel = Channel.CreateUnbounded<Guid>();
        var start = DateTimeOffset.UnixEpoch;
        Guid older = Guid.NewGuid(), ahead = Guid.NewGuid(), twin = Guid.NewGuid();
        var places = new Dictionary<Guid, DateTimeOffset> { [older] = start.AddHours(2), [ahead] = start.AddHours(1), [twin] = start.AddHours(2) };
        var intake = new OrderedIntake(
            channel.Reader.ReadAsync,
            () => (channel.Reader.TryRead(out var id), id),
            (id, _) => Task.FromResult(places[id]));
        foreach (var id in new[] { older, ahead, twin })
        {
            channel.Writer.TryWrite(id);
        }

        List<Guid> taken = [];
        for (var i = 0; i < 3; i++)
        {
            taken.Add(await intake.NextAsync(CancellationToken.None));
        }

        Assert.Equal([ahead, older, twin], taken);
    }
}
