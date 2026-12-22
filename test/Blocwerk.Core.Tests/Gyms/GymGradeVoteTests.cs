// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Grades;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Grade votes on a gym's wall by the people who run the gym, who need no member row there.</summary>
public sealed class GymGradeVoteTests
{
    [Fact]
    public async Task AGymsModerator_WhoLogged_IsOfferedAVote_OtherGymsPeopleAreNot()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h);
        var moderator = await GymKit.AccountAsync(h, "moderator");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var (_, stranger) = await GymKit.GymAsync(h, "Another gym");
        await GymKit.PutWallIntoAsync(h, gymId);

        Assert.False((await s.BlockAsync(moderator)).CanVote);

        await s.LogAsync(moderator);
        Assert.True((await s.BlockAsync(moderator)).CanVote);
        await s.VoteAsync(moderator, "6B");
        Assert.Equal("6B:1", await s.CountsAsync(moderator));

        await s.LogAsync(stranger);
        Assert.Empty(await s.As(stranger).GetAsync(s.BoulderId));
    }
}
