// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Starting a session in a gym from the web: what is asked of the server, and with which key.</summary>
public sealed class GymSessionStateTests
{
    private static readonly Guid Gym = Guid.NewGuid();

    [Fact]
    public async Task AStart_AnsweredWithASessionThatIsOver_IsNoStart()
    {
        var (sessions, key) = (Substitute.For<ISessionService>(), Guid.NewGuid());
        sessions.StartGymSessionAsync(Gym, key).Returns(new ClimbingSession { GymId = Gym, EndedAt = DateTimeOffset.UtcNow });
        var running = new ClimbingSession { GymId = Gym };
        sessions.StartGymSessionAsync(Gym, Arg.Is<Guid?>(k => k != null && k != key)).Returns(running);
        var state = new SessionState(sessions);

        Assert.True(await state.StartInGymAsync(Gym, null, key));

        Assert.Same(running, state.Current);
    }

    [Fact]
    public async Task ASessionAlreadyOpenInTheGym_IsKept()
    {
        var (sessions, open) = (Substitute.For<ISessionService>(), new ClimbingSession { GymId = Gym });
        sessions.GetActiveSessionAsync().Returns(open);
        var state = new SessionState(sessions);

        Assert.True(await state.StartInGymAsync(Gym, null, Guid.NewGuid()));

        Assert.Same(open, state.Current);
        await sessions.DidNotReceiveWithAnyArgs().StartGymSessionAsync(default, default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherSessionThanTheOneShown_IsNotReplaced(bool oneWasShown)
    {
        var (sessions, open) = (Substitute.For<ISessionService>(), new ClimbingSession { WallId = Guid.NewGuid() });
        sessions.GetActiveSessionAsync().Returns(open);
        var state = new SessionState(sessions);

        Assert.False(await state.StartInGymAsync(Gym, oneWasShown ? Guid.NewGuid() : null, Guid.NewGuid()));

        Assert.Same(open, state.Current);
        await sessions.DidNotReceiveWithAnyArgs().StartGymSessionAsync(default, default);
    }

    [Fact]
    public async Task WhenTheServerCannotBeAsked_NothingIsStarted()
    {
        var sessions = Substitute.For<ISessionService>();
        sessions.GetActiveSessionAsync().Returns<ClimbingSession?>(_ => throw new TimeoutException());

        await Assert.ThrowsAsync<TimeoutException>(() => new SessionState(sessions).StartInGymAsync(Gym, null, Guid.NewGuid()));

        await sessions.DidNotReceiveWithAnyArgs().StartGymSessionAsync(default, default);
    }
}
