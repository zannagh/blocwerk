// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using static Blocwerk.Core.Tests.Gyms.GymSectionGradeTests;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym that switches its grades off keeps what the votes given in its levels are worth.</summary>
public sealed class SectionLevelVoteSwitchOffTests
{
    [Fact]
    public async Task SwitchingOff_ChangesNoPoints()
    {
        using var h = new WallTestHarness();
        var (w, table, levels) = await LevelVoteKit.OnAsync(h);
        await SectionBoulderServiceTests.BouldersAs(h, w.Moderator)
            .EditAsync(w.BoulderId, new SectionBoulderInput("6A+", "red", LevelId: levels["5"]));
        var climber = await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber");
        await As(h, climber).CastLevelAsync(w.BoulderId, 1, levels["6"], seen: null);
        var before = Assert.Single(await As(h, climber).GetAsync(w.BoulderId));

        await table.SwitchOffAsync(w.GymId);
        var after = Assert.Single(await As(h, climber).GetAsync(w.BoulderId));

        Assert.Equal(before.Average!.Score, after.Average!.Score);
        Assert.Equal(before.CountsAs, after.CountsAs);
        Assert.Null(after.Levels);
    }
}
