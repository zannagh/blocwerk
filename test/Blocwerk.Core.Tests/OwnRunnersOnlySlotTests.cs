// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Redetect;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Work that waits for a wall's own runner holds none of the server's few slots.</summary>
public class OwnRunnersOnlySlotTests
{
    [Fact]
    public async Task ARedetectPlanThatWaitsForItsOwnRunner_StopsNobodyElse()
    {
        var (waiting, other) = (Guid.NewGuid(), Guid.NewGuid());
        var never = new TaskCompletionSource<PanelRedetectPlan>();
        var asked = new TaskCompletionSource();
        var planner = Substitute.For<IRedetectPlanner>();
        planner.PlanAsync(Arg.Any<User>(), waiting, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(never.Task);
        planner.PlanAsync(Arg.Any<User>(), other, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            asked.TrySetResult();
            return never.Task;
        });
        var runner = new RedetectPlanRunner(
            new RedetectPlanStore(TimeProvider.System), planner, NullLogger<RedetectPlanRunner>.Instance, maxConcurrent: 1, maxQueued: 0,
            ownRunnersOnly: wall => wall == waiting);

        Assert.NotNull(runner.Start(new User { Identifier = "a", DisplayName = "a" }, waiting, Guid.NewGuid()));
        Assert.NotNull(runner.Start(new User { Identifier = "b", DisplayName = "b" }, other, Guid.NewGuid()));

        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task AShapeRunOfSuchAWall_TakesNoSlot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var session = new WallUpdateSession { WallId = h.WallId, StagedGeneration = 1 };
        await using (var db = h.CreateContext())
        {
            db.WallUpdateSessions.Add(session);
            await db.SaveChangesAsync();
        }

        var runner = new WallShapeRecognitionRunner(h.RootContextFactory, new BlocwerkSettings(), NullLogger<WallShapeRecognitionRunner>.Instance);
        Assert.NotNull(await runner.SlotForAsync(session.Id, CancellationToken.None));
        await OwnOnlySwitch.SetAsync(h, h.WallId);

        Assert.Null(await runner.SlotForAsync(session.Id, CancellationToken.None));
    }
}
