// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Ticks logged into a gym's past session: only boulders that hung in that gym on its day.</summary>
public sealed class PastLoggingTickTests
{
    [Fact]
    public async Task ABoulderThatHungThatDay_IsSaved_InsideTheSession_IntoItsActivity()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var session = await OpenAsync(kit);

        var tick = await TickAsync(kit, kit.World.BoulderId, session);

        var stored = await kit.Sessions.GetLoggingSessionAsync();
        Assert.InRange(tick.Timestamp, stored!.StartedAt, stored.EndedAt!.Value);
        Assert.Equal((stored.ActivityId, false), (tick.ActivityId, tick.TimeIsWallClock));
        Assert.NotNull(tick.ActivityId);
    }

    [Fact]
    public async Task ABoulderOfAnotherGym_IsRefused()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var (otherGym, otherOwner) = await GymKit.GymAsync(kit.Harness, "Other");
        var section = await SectionKit.SectionsAs(kit.Harness, otherOwner).AddAsync(otherGym, "Elsewhere");
        Guid elsewhere;
        await using (var db = kit.Harness.CreateContext())
        {
            var boulder = new Boulder { WallId = section.Id, Name = "Far away", CreatedByUserId = otherOwner.Id };
            db.Boulders.Add(boulder);
            await db.SaveChangesAsync();
            elsewhere = boulder.Id;
        }

        var session = await OpenAsync(kit);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => TickAsync(kit, elsewhere, session));
        Assert.Equal(AttemptService.NotInPastSessionMessage, refused.Message);
        Assert.Empty(await kit.LogsAsync());
    }

    [Fact]
    public async Task ABoulderArchivedAfterThatDay_IsAccepted()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var session = await OpenAsync(kit);
        await kit.ChangeAsync(kit.World.BoulderId, b => (b.IsArchived, b.ArchivedAt) = (true, PastBoulderKit.Start.AddDays(5)));

        await TickAsync(kit, kit.World.BoulderId, session);

        Assert.Single(await kit.LogsAsync());
    }

    [Fact]
    public async Task ABoulderSetAfterThatDay_IsRefused()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var session = await OpenAsync(kit);
        await kit.ChangeAsync(kit.World.BoulderId, b => b.SetOn = PastBoulderKit.Day.AddDays(1));

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => TickAsync(kit, kit.World.BoulderId, session));

        Assert.Equal(AttemptService.NotInPastSessionMessage, refused.Message);
        Assert.Empty(await kit.LogsAsync());
    }

    private static Task<ClimbingSession> OpenAsync(PastBoulderKit kit) =>
        kit.Sessions.OpenPastSessionAsync(kit.World.GymId, null, PastBoulderKit.Start, 90);

    private static Task<Attempt> TickAsync(PastBoulderKit kit, Guid boulderId, ClimbingSession session) =>
        PastLoggingKit.AttemptsAs(kit.Harness, PastLoggingKit.Current(kit.Climber)).LogPastAttemptAsync(boulderId, AttemptType.Send, session.Id);
}
