// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Requests for a gym when two accounts are joined, and the notice about them.</summary>
public sealed class GymRequestAccountTests
{
    [Fact]
    public async Task JoiningTwoAccounts_KeepsWhatEitherAskedForAndDecided()
    {
        using var h = new WallTestHarness();
        var (source, target, other) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"), await GymKit.AccountAsync(h, "other"));
        await using (var db = h.CreateContext())
        {
            db.GymRequests.AddRange(Request("Asked", source.Id), Request("Decided", other.Id, source.Id), Request("Own", target.Id), Request("Strange", other.Id, other.Id));
            await db.SaveChangesAsync();
        }

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        await using var after = h.CreateContext();
        var rows = await after.GymRequests.OrderBy(r => r.Name).Select(r => new { r.Name, r.UserId, r.DecidedByUserId }).ToListAsync();
        Assert.Equal(
            [("Asked", target.Id, null), ("Decided", other.Id, target.Id), ("Own", target.Id, null), ("Strange", other.Id, (Guid?)other.Id)],
            rows.Select(r => (r.Name, r.UserId, r.DecidedByUserId)));
    }

    [Fact]
    public void EveryKindOfNotice_HasItsOwnBit()
    {
        var kinds = Enum.GetNames<NotificationType>().Select(n => (int)Enum.Parse<NotificationType>(n)).Where(v => v != 0).ToList();

        Assert.Equal(kinds.Count, kinds.Distinct().Count());
        Assert.Contains((int)NotificationType.GymRequests, kinds.Where(int.IsPow2));
    }

    private static GymRequest Request(string name, Guid userId, Guid? decidedBy = null) => new()
    {
        Name = name, Address = "Freiburg", Reason = "Many climb there.", UserId = userId, DecidedByUserId = decidedBy,
        Status = decidedBy is null ? GymRequestStatus.Pending : GymRequestStatus.Declined,
    };
}
