// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Requests for another wall when an account is deleted or two are joined.</summary>
public sealed class WallRequestAccountTests
{
    [Fact]
    public async Task DeletingAnAccount_TakesItsRequests_AndItsNameFromWhatItDecided()
    {
        using var h = new WallTestHarness();
        var (gone, other) = (await GymKit.AccountAsync(h, "gone"), await GymKit.AccountAsync(h, "other"));
        await AddAsync(h, Request("Theirs", gone.Id), Request("Decided", other.Id, gone.Id));

        await using (var db = h.CreateContext())
        {
            await GymAccountChanges.EraseAsync(db, gone.Id, NullLogger.Instance, default);
        }

        Assert.Equal([("Decided", other.Id, (Guid?)null)], await RowsAsync(h));
    }

    [Fact]
    public async Task JoiningTwoAccounts_KeepsOneWaitingRequest_AndEverythingDecided()
    {
        using var h = new WallTestHarness();
        var (source, target, other) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"), await GymKit.AccountAsync(h, "other"));
        await AddAsync(
            h, Request("Dropped", source.Id), Request("Answered", source.Id, other.Id), Request("Decided", other.Id, source.Id), Request("Kept", target.Id));

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        Assert.Equal(
            [("Answered", target.Id, other.Id), ("Decided", other.Id, target.Id), ("Kept", target.Id, (Guid?)null)],
            await RowsAsync(h));
    }

    private static WallRequest Request(string reason, Guid userId, Guid? decidedBy = null) => new()
    {
        Reason = reason, UserId = userId, DecidedByUserId = decidedBy,
        Status = decidedBy is null ? WallRequestStatus.Pending : WallRequestStatus.Declined,
    };

    private static async Task AddAsync(WallTestHarness h, params WallRequest[] requests)
    {
        await using var db = h.CreateContext();
        db.WallRequests.AddRange(requests);
        await db.SaveChangesAsync();
    }

    private static async Task<List<(string Reason, Guid UserId, Guid? DecidedBy)>> RowsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var rows = await db.WallRequests.IgnoreQueryFilters().OrderBy(r => r.Reason).ToListAsync();
        return rows.Select(r => (r.Reason, r.UserId, r.DecidedByUserId)).ToList();
    }
}
