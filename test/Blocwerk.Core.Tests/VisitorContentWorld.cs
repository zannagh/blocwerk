// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A public wall with one member who shares their info and one who does not, a visible boulder, and the visitor content routes over it.</summary>
internal sealed class VisitorContentWorld : IDisposable
{
    private VisitorContentWorld(WallTestHarness harness) => Harness = harness;

    private readonly DataProtectedVisitKeys visits = new(new EphemeralDataProtectionProvider());

    public WallTestHarness Harness { get; }

    /// <summary>Gets the server's visit keys, as the app registers them.</summary>
    public IVisitKeys Visits => visits;

    /// <summary>A visit token the server would hand out for the wall.</summary>
    public string NewVisit() => visits.Issue(Harness.WallId);

    public User Sharing { get; private set; } = null!;

    public User Hidden { get; private set; } = null!;

    public Guid BoulderId { get; private set; }

    public static async Task<VisitorContentWorld> CreateAsync()
    {
        var w = new VisitorContentWorld(new WallTestHarness());
        await w.Harness.SeedWallAsync(holdCount: 0);
        w.Sharing = await w.Harness.AddMemberAsync("sharing@test", WallRole.Member);
        w.Hidden = await w.Harness.AddMemberAsync("hidden@test", WallRole.Member);
        await w.SetSharingAsync(w.Sharing.Id, true);
        w.BoulderId = await w.BoulderAsync(_ => { });
        await w.SetPublicAsync(true);
        return w;
    }

    public static ICurrentUserService Nobody()
    {
        var nobody = Substitute.For<ICurrentUserService>();
        nobody.GetCurrentUserAsync().Returns(_ => Task.FromException<User>(new UnauthorizedAccessException()));
        return nobody;
    }

    public BetaVideoService VideosForNobody() => Videos(Nobody());

    public BetaVideoService VideosFor(User user)
    {
        var someone = Substitute.For<ICurrentUserService>();
        someone.GetCurrentUserAsync().Returns(user);
        return Videos(someone);
    }

    public async Task<Guid> BoulderAsync(Action<Boulder> configure)
    {
        await using var db = Harness.CreateContext();
        var boulder = new Boulder { WallId = Harness.WallId, Name = "B" + Guid.NewGuid().ToString("N")[..6], CreatedByUserId = Harness.Owner.Id };
        configure(boulder);
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    public async Task CommentAsync(User author, string text)
    {
        await using var db = Harness.CreateContext();
        var last = await db.BoulderComments.Where(c => c.BoulderId == BoulderId).CountAsync();
        db.BoulderComments.Add(new BoulderComment
        {
            BoulderId = BoulderId, UserId = author.Id, Text = text, CreatedAt = DateTimeOffset.UtcNow.AddMinutes(last),
        });
        await db.SaveChangesAsync();
    }

    public async Task<Guid> VideoAsync(User uploader, BetaVideoEncodingStatus status = BetaVideoEncodingStatus.Ready, Guid? boulderId = null)
    {
        await using var db = Harness.CreateContext();
        var video = new BetaVideo
        {
            BoulderId = boulderId ?? BoulderId, UploadedByUserId = uploader.Id, ContentType = "video/mp4", Data = [1, 2, 3, 4],
            Thumbnail = [9, 9, 9], EncodingStatus = status, MetadataRemovedAt = DateTimeOffset.UtcNow,
        };
        db.BetaVideos.Add(video);
        await db.SaveChangesAsync();
        return video.Id;
    }

    /// <summary>A signed-in stranger who has blocked <paramref name="blocked"/>.</summary>
    public async Task<User> VisitorBlockingAsync(User blocked)
    {
        var visitor = await MeProfileControllerTests.AddUserAsync(Harness, $"visitor-{Guid.NewGuid():N}@test");
        await using var db = Harness.CreateContext();
        db.UserBlocks.Add(new UserBlock { BlockerId = visitor.Id, BlockedId = blocked.Id });
        await db.SaveChangesAsync();
        return visitor;
    }

    public async Task SetPublicAsync(bool isPublic)
    {
        await using var db = Harness.CreateContext();
        (await db.Walls.FirstAsync(x => x.Id == Harness.WallId)).IsPublic = isPublic;
        await db.SaveChangesAsync();
    }

    public async Task SetSharingAsync(Guid userId, bool shares)
    {
        await using var db = Harness.CreateContext();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, shares)
            .SetProperty(u => u.SharedInfoBefore, u => u.SharedInfoBefore || shares));
    }

    public async Task<string?> GetAsync(
        Func<Guid, string, Guid, HttpContext, CancellationToken, Task<IResult>> route, string visit, Guid boulderId,
        Guid? wallId = null, User? viewer = null)
    {
        var currentUser = Nobody();
        if (viewer is not null)
        {
            currentUser = Substitute.For<ICurrentUserService>();
            currentUser.GetCurrentUserAsync().Returns(viewer);
        }

        var services = new ServiceCollection()
            .AddSingleton(Harness.RootContextFactory)
            .AddSingleton(new PublicOnlyDbContextFactory(Harness.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On))
            .AddSingleton<IVisitKeys>(visits)
            .AddSingleton(currentUser)
            .AddLogging()
            .BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();
        var result = await route(wallId ?? Harness.WallId, visit, boulderId, http, default);
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        if (result is NotFound)
        {
            return null;
        }

        await result.ExecuteAsync(http);
        return Encoding.UTF8.GetString(((MemoryStream)http.Response.Body).ToArray());
    }

    /// <summary>What the visit and clip routes resolve, for a host that maps them itself (the pipeline tests).</summary>
    public void AddServices(IServiceCollection services, Blocwerk.Core.Access.PublicWallsSwitch publicWalls, ICurrentUserService currentUser)
    {
        services.AddSingleton(Harness.RootContextFactory);
        services.AddSingleton(new PublicOnlyDbContextFactory(Harness.RootContextFactory, publicWalls));
        services.AddSingleton<IVisitKeys>(visits);
        services.AddSingleton(currentUser);
        services.AddSingleton(Substitute.For<IKioskContext>());
        services.AddSingleton<IVisitorReadBudget>(sp => new HttpVisitorReadBudget(sp.GetRequiredService<IHttpContextAccessor>()));
        services.AddSingleton<IBetaVideoService>(sp => Videos(currentUser, publicWalls, sp.GetRequiredService<IVisitorReadBudget>()));
    }

    public void Dispose() => Harness.Dispose();

    private BetaVideoService Videos(
        ICurrentUserService currentUser, Blocwerk.Core.Access.PublicWallsSwitch? publicWalls = null, IVisitorReadBudget? budget = null) => new(
        Harness.DbContextFactory, currentUser, Harness.ActivityLog, Harness.BetaStorage, NullLogger<BetaVideoService>.Instance,
        publicAccess: new PublicVideoAccess(
            Harness.RootContextFactory,
            new PublicOnlyDbContextFactory(Harness.RootContextFactory, publicWalls ?? Blocwerk.Core.Access.PublicWallsSwitch.On),
            budget));
}
