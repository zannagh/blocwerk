// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.OAuthFlow;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Whichever way a password is set, it ends the browser sessions of its person; a refused one ends nothing.</summary>
public sealed class NewPasswordEndsSessionsTests : IDisposable
{
    private const string Old = "the-old-password";
    private const string New = "the-new-password";
    private readonly WallTestHarness h = new();
    private readonly ManualClock clock = new(DateTimeOffset.UtcNow);
    private readonly IAccountSessionStates states = Substitute.For<IAccountSessionStates>();

    public void Dispose() => h.Dispose();

    [Theory]
    [InlineData("first")]
    [InlineData("changed")]
    [InlineData("reset")]
    public async Task ANewPassword_EndsTheSessions_AndLeavesAppsKeysAndOtherPeopleAlone(string how)
    {
        var other = await SeedAsync(withPassword: how != "first");
        var service = Service();

        if (how == "reset")
        {
            await service.ResetPasswordAsync(h.Owner.Id, New);
        }
        else
        {
            var ended = await service.SetPasswordAsync(h.Owner.Id, "climber", New, how == "first" ? null : Old);
            Assert.Equal(clock.GetUtcNow().ToUnixTimeMilliseconds(), ended.ToUnixTimeMilliseconds());
        }

        await using var db = h.CreateContext();
        var owner = await db.Users.SingleAsync(u => u.Id == h.Owner.Id);
        Assert.True(h.PasswordService.Verify(owner.PasswordHash!, New));
        Assert.Equal(clock.GetUtcNow().ToUnixTimeMilliseconds(), owner.SessionsEndedAt?.ToUnixTimeMilliseconds());
        Assert.Equal(other.Id, (await db.PushSubscriptions.SingleAsync()).UserId);
        Assert.Null((await db.ApiKeys.SingleAsync()).RevokedAt);
        Assert.Null((await db.Users.SingleAsync(u => u.Id == other.Id)).SessionsEndedAt);
        states.Received(1).Forget(h.Owner.Id);
    }

    /// <summary>Until it is stored, the old password still signs in: such a session must not be younger than the ending.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSessionsEnd_AfterTheSlowHash_NotBeforeIt(bool reset)
    {
        await SeedAsync(withPassword: true);
        var hashed = DateTimeOffset.MinValue;
        var slow = Substitute.For<IPasswordService>();
        slow.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        slow.Hash(New).Returns(_ =>
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            hashed = clock.GetUtcNow();
            return "hash";
        });
        var service = new PasswordLoginService(h.DbContextFactory, slow, null, states, clock);

        await (reset ? service.ResetPasswordAsync(h.Owner.Id, New) : service.SetPasswordAsync(h.Owner.Id, "climber", New, Old));

        await using var db = h.CreateContext();
        var ended = (await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).SessionsEndedAt;
        Assert.Equal(hashed.ToUnixTimeMilliseconds(), ended?.ToUnixTimeMilliseconds());
    }

    [Theory]
    [InlineData("climber", New, "wrong")]
    [InlineData("climber", New, null)]
    [InlineData("climber", "short", Old)]
    [InlineData("taken", New, Old)]
    public async Task ARefusedChange_EndsNothing(string username, string password, string? current)
    {
        var other = await SeedAsync(withPassword: true);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == other.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LoginUsername, "taken"));
        }

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Service().SetPasswordAsync(h.Owner.Id, username, password, current));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().ResetPasswordAsync(h.Owner.Id, "short"));

        await using var after = h.CreateContext();
        var owner = await after.Users.SingleAsync(u => u.Id == h.Owner.Id);
        Assert.Null(owner.SessionsEndedAt);
        Assert.True(h.PasswordService.Verify(owner.PasswordHash!, Old));
        Assert.Equal(2, await after.PushSubscriptions.CountAsync());
        states.DidNotReceiveWithAnyArgs().Forget(default);
    }

    private static PushSubscription Push(User user) => new() { UserId = user.Id, Endpoint = $"https://push.test/{user.Id}", P256dh = "p", Auth = "a" };

    private PasswordLoginService Service() => new(h.DbContextFactory, h.PasswordService, null, states, clock);

    private async Task<User> SeedAsync(bool withPassword)
    {
        await h.SeedWallAsync();
        var other = await h.AddMemberAsync("other@test", WallRole.Member);
        var hash = withPassword ? h.PasswordService.Hash(Old) : null;
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == h.Owner.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, hash).SetProperty(u => u.LoginUsername, "climber"));
        db.AddRange(Push(h.Owner), Push(other), new ApiKey { UserId = h.Owner.Id, Name = "App", KeyHash = "hash", Prefix = "pre" });
        await db.SaveChangesAsync();
        return other;
    }
}
