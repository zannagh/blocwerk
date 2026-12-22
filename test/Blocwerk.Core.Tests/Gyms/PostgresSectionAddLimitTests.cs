// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>On a real database: the daily limit on adding boulders holds for somebody who adds several at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresSectionAddLimitTests
{
    private const int AtOnce = 8;

    [PostgresFact]
    public async Task WithOneLeftForToday_OfManyAtOnce_ExactlyOneIsAdded()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            db.ActivityLog.AddRange(Enumerable.Range(0, SectionLimits.Boulders - 1).Select(_ => new ActivityLogEntry
            {
                WallId = w.SectionId, BoulderId = w.BoulderId, UserId = climber.Id, Type = ActivityType.BoulderCreated, Timestamp = DateTimeOffset.UtcNow.AddHours(-1),
            }));
            await db.SaveChangesAsync();
        }

        var standing = (await SectionOpenEditingTests.As(h, climber).ListAsync(w.SectionId))!.Boulders.Count;
        var refusals = await Task.WhenAll(Enumerable.Range(0, AtOnce).Select(_ => Task.Run(async () =>
        {
            try
            {
                await SectionOpenEditingTests.As(h, climber).AddAsync(w.SectionId, new SectionBoulderInput("6A", "red"));
                return null;
            }
            catch (UserFacingException ex)
            {
                return ex.Message;
            }
        })));

        Assert.Single(refusals, r => r is null);
        Assert.Equal(AtOnce - 1, refusals.Count(r => r == SectionLimits.Message));
        Assert.Equal(standing + 1, (await SectionOpenEditingTests.As(h, climber).ListAsync(w.SectionId))!.Boulders.Count);
    }
}
