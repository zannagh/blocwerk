// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym's level in a list of what somebody climbed, which holds boulders of walls too.</summary>
public sealed class LoggedLevelTextTests
{
    [Fact]
    public async Task ALevel_IsNamedAsALevel_SoItIsNotReadAsAGrade()
    {
        using var h = new WallTestHarness();
        var (w, _, _) = await LevelVoteKit.OnAsync(h);
        var climber = await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber");
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(climber);
        var progression = new ProgressionService(h.DbContextFactory, current, h.WallService, NullLogger<ProgressionService>.Instance);
        Guid activityId;
        await using (var db = h.CreateContext())
        {
            activityId = db.Attempts.Single(a => a.UserId == climber.Id).ActivityId!.Value;
        }

        var row = Assert.Single((await progression.GetActivityAsync(activityId))!.Boulders);

        Assert.Equal(("Level 5", "6B"), (row.Level, row.Grade));
    }
}
