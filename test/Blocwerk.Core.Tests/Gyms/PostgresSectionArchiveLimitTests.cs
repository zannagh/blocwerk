// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>On a real database: the daily limit on marking boulders as gone holds for somebody who marks several at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresSectionArchiveLimitTests
{
    [PostgresFact]
    public async Task WithOneLeftForToday_OfManyAtOnce_ExactlyOneGoes()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            db.GymLog.AddRange(Enumerable.Range(0, SectionLimits.Archived - 1).Select(_ => new GymLogEntry
            {
                GymId = w.GymId, ActorId = climber.Id, Type = GymLogType.BoulderArchived, Details = "boulder x", Timestamp = DateTimeOffset.UtcNow.AddHours(-1),
            }));
            await db.SaveChangesAsync();
        }

        var ids = new List<Guid> { w.BoulderId };
        while (ids.Count < 8)
        {
            ids.Add(await SectionKit.BoulderAsync(h, w));
        }

        var refusals = await Task.WhenAll(ids.Select(id => Task.Run(async () =>
        {
            try
            {
                await SectionOpenEditingTests.As(h, climber).ArchiveAsync(id);
                return null;
            }
            catch (UserFacingException ex)
            {
                return ex.Message;
            }
        })));

        Assert.Single(refusals, r => r is null);
        Assert.Equal(ids.Count - 1, refusals.Count(r => r == SectionLimits.Message));
        Assert.Equal(ids.Count - 1, (await SectionOpenEditingTests.As(h, climber).ListAsync(w.SectionId))!.Boulders.Count);
    }
}
