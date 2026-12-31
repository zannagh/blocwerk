// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs.Priority;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Who asked now counts, not who made the row, and work counts from when it was put in line.</summary>
public class JobPriorityAskerTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(30);

    [Fact]
    public async Task AnOldCapturePutInLineNow_CountsFromNow_WithTheAskersPriority()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var admin = await JobPriorityOrderTests.AddUserAsync(h, IdentityRole.Admin, null);
        var capture = new WallCapture { WallId = h.WallId, CreatedByUserId = h.Owner.Id, CreatedAt = DateTimeOffset.UtcNow.AddDays(-400) };
        await using (var db = h.CreateContext())
        {
            db.WallCaptures.Add(capture);
            await db.SaveChangesAsync();
        }

        var tickets = new WorkTickets();
        tickets.Put(capture.Id, admin);
        var ticket = tickets.Of(capture.Id);
        var place = await WorkPlace.OfCaptureAsync(h.RootContextFactory, capture.Id, ticket, Step, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(ticket.QueuedAt - (5 * Step), place);
    }

    [Fact]
    public void WorkTheAppPutsBack_KeepsWhoAskedForIt()
    {
        var tickets = new WorkTickets();
        var (id, asker) = (Guid.NewGuid(), Guid.NewGuid());

        tickets.Put(id, asker);
        tickets.Put(id, null);

        Assert.Equal(asker, tickets.Of(id).AskedBy);
    }

    [Fact]
    public async Task A3DJob_TakesThePriorityOfWhoAskedNow_NotOfTheCapturesCreator()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var admin = await JobPriorityOrderTests.AddUserAsync(h, IdentityRole.Admin, null);
        await JobPriorityOrderTests.SetPriorityAsync(h, h.Owner.Id, 0);

        GpuJob job;
        using (JobAsker.Begin(admin))
        {
            job = await f.AddJobAsync(h.WallId);
        }

        Assert.Equal(job.CreatedAt - (5 * f.Queue.Options.PriorityStep), job.SortAt);
    }

    [Fact]
    public async Task ARecognitionJob_QueuedInAnAskersFlow_TakesTheirPriority()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var admin = await JobPriorityOrderTests.AddUserAsync(h, IdentityRole.Admin, null);

        using var asked = JobAsker.Begin(admin);
        var job = await f.EnqueueAsync(RecognitionLane.Background, requestedBy: JobAsker.Current);

        Assert.Equal(job.CreatedAt - (5 * f.Options.PriorityStep), job.SortAt);
    }

    [Theory]
    [InlineData(null, 4, 4)]
    [InlineData(1, 4, 1)]
    public async Task Merging_KeepsTheStayingAccountsPriority_ElseTakesTheOthers(int? target, int? source, int expected)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (from, to) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        await JobPriorityOrderTests.SetPriorityAsync(h, from.Id, source);
        await JobPriorityOrderTests.SetPriorityAsync(h, to.Id, target);

        await new Services.AccountMergeService(h.DbContextFactory, NullLogger<Services.AccountMergeService>.Instance)
            .MergeUsersAsync(from.Id, to.Id);

        await using var db = h.CreateContext();
        Assert.Equal(expected, db.Users.Where(u => u.Id == to.Id).Select(u => u.JobPriority).Single());
    }
}
