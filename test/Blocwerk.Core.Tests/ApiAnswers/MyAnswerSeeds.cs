// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>Full values the caller's own routes answer from: every list has an item and every optional part is there.</summary>
internal static class MyAnswerSeeds
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 18, 0, 0, TimeSpan.Zero);

    public static HangboardSession Hangboard() => new()
    {
        EdgeSizeMm = 20,
        AdditionalWeightKg = 2.5,
        Duration = TimeSpan.FromSeconds(35),
        Sets = 5,
        Timestamp = Start,
        Notes = "Half crimp",
    };

    public static PullupSession Pullups() =>
        new() { Repetitions = 32, AdditionalWeightKg = 5, Sets = 4, Timestamp = Start, Notes = "Strict" };

    public static ActivityDetail Detail() => new(
        Guid.NewGuid(),
        new DateOnly(2026, 12, 29),
        Start,
        60,
        true,
        [new BoulderAttemptSummary("Red one", "6A", AttemptType.Send, 2, 3)],
        [Hangboard()],
        [Pullups()],
        "Test Wall",
        "Boulder Hall",
        5,
        ActivityEffortSource.User,
        ActivityTimeSource.LiveSession,
        3,
        Sessions: [new ActivitySession(Guid.NewGuid(), false, Start, Start.AddHours(1))]);

    public static ClimbingSession Session(Guid wallId) => new()
    {
        WallId = wallId,
        Wall = new Wall { Name = "Test Wall" },
        GymId = Guid.NewGuid(),
        GymName = "Boulder Hall",
        StartedAt = Start,
        EndedAt = Start.AddHours(1),
        AutoClosed = true,
        ActivityId = Guid.NewGuid(),
        ClosesAt = Start.AddHours(3),
        LoggingOpenedAt = Start,
        Project = new SessionProject(Guid.NewGuid(), wallId, "Red one", "6A", ["6A", "6B"]),
    };
}
