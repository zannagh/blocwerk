// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// What somebody barred from a gym reads when they log, rate or vote there: a sentence about the gym, not about a wall's
/// members, and a 403 from every endpoint. In a hidden gym they learn nothing.
/// </summary>
public sealed class SectionRefusalTextTests
{
    [Fact]
    public async Task ABarredClimber_ReadsTheGymsSentence_WithA403()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await BarredAsync(h);

        foreach (var (name, write) in Writes(h, w, climber))
        {
            var refused = await Record.ExceptionAsync(write);
            Assert.True(refused is InvalidOperationException { Message: GymClimberAccess.NotNow }, $"{name}: {refused?.Message}");
            Assert.Equal(403, Assert.IsType<ObjectResult>(DeviceBoulderActionRefusal.From(refused!)).StatusCode);
        }

        foreach (var hideBoulders in new[] { false, true })
        {
            var answer = Assert.IsType<ObjectResult>(await OfflineActionRunner.RunAsync(
                w.BoulderId, () => throw new InvalidOperationException(GymClimberAccess.NotNow), hideBoulders));
            var error = Assert.IsType<OfflineActionError>(answer.Value);
            Assert.Equal((403, GymClimberAccess.NotNow, true), (answer.StatusCode, error.Message, error.Permanent));
        }
    }

    [Fact]
    public async Task InAHiddenGym_TheRefusalTellsNothing()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await BarredAsync(h);
        await GymKit.HideAsync(h, w.GymId);

        foreach (var (name, write) in Writes(h, w, climber))
        {
            var refused = await Record.ExceptionAsync(write);
            Assert.True(refused is InvalidOperationException { Message: BoulderMemberGuard.NotAMember or "Boulder not found" }, $"{name}: {refused?.Message}");
        }
    }

    private static Dictionary<string, Func<Task>> Writes(WallTestHarness h, SectionWorld w, User climber)
    {
        var current = Substitute.For<Abstractions.ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(climber);
        var votes = new GradeVoteService(h.DbContextFactory, current, NullLogger<GradeVoteService>.Instance);
        var kit = new ClimberKit(h, climber).Writes(w.BoulderId);
        return new()
        {
            ["log"] = kit["log"],
            ["rating"] = kit["rating"],
            ["vote"] = () => votes.CastAsync(w.BoulderId, 1, "6B", seen: null),
        };
    }

    private static async Task<(SectionWorld World, User Climber)> BarredAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await using var db = h.CreateContext();
        db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id });
        await db.SaveChangesAsync();
        return (w, climber);
    }
}
