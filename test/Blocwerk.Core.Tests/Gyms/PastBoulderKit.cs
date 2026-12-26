// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The kit's section with its one boulder of no set day, a climber, and a clock a day after the session that is added.</summary>
internal sealed class PastBoulderKit : IDisposable
{
    /// <summary>18:00 on the 9th, as a phone in Berlin sends it.</summary>
    public static readonly DateTimeOffset Start = new(2026, 3, 9, 18, 0, 0, TimeSpan.FromHours(1));

    public static readonly DateOnly Day = new(2026, 3, 9);

    public WallTestHarness Harness { get; private init; } = new();

    public SectionWorld World { get; private set; } = null!;

    public User Climber { get; private set; } = null!;

    public static async Task<PastBoulderKit> CreateAsync(WallTestHarness? harness = null)
    {
        var kit = harness is null ? new PastBoulderKit() : new PastBoulderKit { Harness = harness };
        kit.World = await SectionKit.WorldAsync(kit.Harness);
        kit.Climber = await GymKit.AccountAsync(kit.Harness, "climber");
        return kit;
    }

    public SessionService Sessions => GymKit.SessionsAs(Harness, Climber, new MutableTestClock(new DateTimeOffset(2026, 3, 10, 18, 0, 0, TimeSpan.Zero)));

    public Task<ClimbingSession> AddAsync(Guid? key, params (Guid Boulder, AttemptType Type)[] picks) => Sessions.AddPastSessionAsync(
        World.GymId, Start, 90, key, picks.Select(p => new PastSessionBoulder(p.Boulder, p.Type)).ToList());

    public async Task<List<Guid>> OfferedAsync(User? who = null) =>
        (await SectionBoulderServiceTests.BouldersAs(Harness, who ?? Climber).OnDayAsync(World.GymId, Day))
            .Sections.SelectMany(s => s.Boulders).Select(b => b.Id).ToList();

    public async Task ChangeAsync(Guid boulderId, Action<Boulder> change)
    {
        await using var db = Harness.CreateContext();
        change(await db.Boulders.IgnoreQueryFilters().SingleAsync(b => b.Id == boulderId));
        await db.SaveChangesAsync();
    }

    public async Task LoggedBeforeAsync(Guid boulderId, User who, AttemptType type)
    {
        await using var db = Harness.CreateContext();
        db.Attempts.Add(new Attempt { BoulderId = boulderId, UserId = who.Id, Type = type, Timestamp = Start.ToUniversalTime().AddHours(-2) });
        await db.SaveChangesAsync();
    }

    public async Task<List<Attempt>> LogsAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.Attempts.IgnoreQueryFilters().AsNoTracking().Where(a => a.UserId == Climber.Id).ToListAsync();
    }

    public async Task<int> SessionCountAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.ClimbingSessions.IgnoreQueryFilters().CountAsync();
    }

    public void Dispose() => Harness.Dispose();
}
