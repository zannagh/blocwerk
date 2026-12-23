// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// An app admin's suspension: who may suspend whom, and that a suspended account can neither sign in nor act through a
/// session it still holds, until it is unsuspended.
/// </summary>
public sealed class UserSuspensionTests
{
    [Fact]
    public async Task ASuspendedAccount_CannotResolveItsSession_OrPassItsPassword_UntilUnsuspended()
    {
        using var h = new WallTestHarness();
        using var f = RunnerFixture.WithoutWall(h);
        var s = await ModerationScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == s.Member.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.PasswordHash, h.PasswordService.Hash("climb-on")));
        }

        h.ActingUser = s.AppAdmin;
        await Suspensions(h, f).SuspendAsync(s.Member.Id);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => SessionOf(h, s.Member.Id).GetCurrentUserAsync());
        Assert.Equal(PasswordCheckOutcome.Failed, (await PasswordCheckAsync(h, s.Member.Id)).Outcome);

        // A write as the suspended member fails at the session, before any service reaches the wall.
        var comments = new CommentService(h.DbContextFactory, SessionOf(h, s.Member.Id), h.ActivityLog, NullLogger<CommentService>.Instance);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => comments.AddCommentAsync(s.BoulderId, "still here"));

        await Suspensions(h, f).UnsuspendAsync(s.Member.Id);
        Assert.Equal(s.Member.Id, (await SessionOf(h, s.Member.Id).GetCurrentUserAsync()).Id);
        Assert.Equal(PasswordCheckOutcome.Passed, (await PasswordCheckAsync(h, s.Member.Id)).Outcome);
    }

    [Fact]
    public async Task OnlyAnAppAdmin_Suspends_AndNeitherThemselvesNorAnotherAdmin()
    {
        using var h = new WallTestHarness();
        using var f = RunnerFixture.WithoutWall(h);
        var s = await ModerationScenario.SeedAsync(h);
        var secondAdmin = await h.AddMemberAsync("second-admin@test", Enums.WallRole.Member);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == secondAdmin.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Role, Enums.IdentityRole.Admin));
        }

        h.ActingUser = s.WallAdmin;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Suspensions(h, f).SuspendAsync(s.Member.Id));

        h.ActingUser = s.AppAdmin;
        Assert.Equal(UserSuspensionService.SelfMessage, (await Assert.ThrowsAsync<UserFacingException>(() => Suspensions(h, f).SuspendAsync(s.AppAdmin.Id))).Message);
        Assert.Equal(UserSuspensionService.AdminMessage, (await Assert.ThrowsAsync<UserFacingException>(() => Suspensions(h, f).SuspendAsync(secondAdmin.Id))).Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Suspensions(h, f).SuspendAsync(Guid.NewGuid()));

        await using var check = h.CreateContext();
        Assert.False(await check.Users.AnyAsync(u => u.SuspendedAt != null));
    }

    [Fact]
    public async Task Suspending_RequeuesTheJobsTheirRunnerHadClaimed()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var appAdmin = new User { Identifier = "app-admin@test", DisplayName = "App Admin", Role = Enums.IdentityRole.Admin };
        await using (var seed = h.CreateContext())
        {
            seed.Users.Add(appAdmin);
            await seed.SaveChangesAsync();
        }

        var created = await new GpuRunnerService(h.DbContextFactory, h.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance)
            .CreateAsync(h.WallId, "gpu");
        var runner = (await f.Queue.AuthenticateAsync(created.Key, CancellationToken.None))!;
        var job = await f.AddJobAsync(h.WallId);
        await f.Queue.TryClaimAsync(runner, null, CancellationToken.None);

        h.ActingUser = appAdmin;
        await Suspensions(h, f).SuspendAsync(h.Owner.Id);

        await using var db = h.CreateContext();
        var row = await db.GpuJobs.SingleAsync(j => j.Id == job.Id);
        Assert.Equal((GpuJobStatus.Queued, (Guid?)null), (row.Status, row.ClaimedByRunnerId));
    }

    private static UserSuspensionService Suspensions(WallTestHarness h, RunnerFixture f) =>
        new(h.DbContextFactory, h.CurrentUser, NullLogger<UserSuspensionService>.Instance, f.Queue, f.NewRecognitionQueue());

    private static Task<PasswordCheckResult> PasswordCheckAsync(WallTestHarness h, Guid userId)
    {
        using var db = h.CreateContext();
        var user = db.Users.AsNoTracking().Single(u => u.Id == userId);
        var check = new PasswordCredentialCheck(
            Substitute.For<IPasswordLoginService>(),
            h.PasswordService,
            new LoginLockoutService(h.DbContextFactory),
            Substitute.For<ITotpService>(),
            h.DbContextFactory,
            null!);
        return check.CheckPasswordAsync(user, "climb-on");
    }

    // What a password session's cookie carries for the account: its exact id.
    private static CurrentUserService SessionOf(WallTestHarness h, Guid userId)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "member"), new Claim(ClaimTypes.Name, "member"), new Claim("uid", userId.ToString())],
            "Cookies"));
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext { User = principal });
        return new CurrentUserService(
            new BlocwerkSettings(),
            h.DbContextFactory,
            Substitute.For<IPasswordLoginService>(),
            Substitute.For<ITotpService>(),
            authenticationStateProvider: null,
            accessor: accessor);
    }
}
