// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Access;

/// <summary>An anonymous request can't save; background work and every other request still can.</summary>
public sealed class AnonymousRequestWriteTests
{
    [Fact]
    public async Task ASave_OnAnAnonymousRequestContext_Throws()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using var db = h.CreateContext();
        db.AnonymousRequest = true;
        (await db.Walls.FirstAsync(w => w.Id == h.WallId)).Name = "Changed";

        await Assert.ThrowsAsync<AnonymousWriteException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task AContextMadeBeforeTheRequestWasMarked_IsRefusedSavesOnceItIs()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var mark = new AnonymousRequestMark();
        await using var db = h.CreateContext();
        db.RequestMark = mark;
        (await db.Walls.FirstAsync(w => w.Id == h.WallId)).Name = "Changed";

        mark.Mark();

        await Assert.ThrowsAsync<AnonymousWriteException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task ASaveWithNothingToWrite_OnAnAnonymousRequestContext_Passes()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using var db = h.CreateContext();
        db.AnonymousRequest = true;

        Assert.Equal(0, await db.SaveChangesAsync());
    }

    [Fact]
    public async Task BackgroundWork_WithNoUserAndNoStamp_StillSaves()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using var db = h.CreateContext();
        (await db.Walls.FirstAsync(w => w.Id == h.WallId)).Name = "Renamed by a job";

        Assert.Equal(1, await db.SaveChangesAsync());
    }

    [Fact]
    public async Task APublicOnlyContext_CanNeverSave()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On).CreateDbContext();
        db.Users.Add(new User { Identifier = "x@test" });

        await Assert.ThrowsAsync<AnonymousWriteException>(() => db.SaveChangesAsync());
    }

    [Theory]
    [InlineData("GET", "/api/walls/abc/documents", false, false, false, true)]
    [InlineData("HEAD", "/api/walls/abc/documents", false, false, false, true)]
    [InlineData("GET", "/api/walls/abc/documents", true, false, false, false)]
    [InlineData("POST", "/api/walls/abc/documents", false, false, false, false)]
    [InlineData("GET", "/public/walls", false, false, false, true)]
    [InlineData("GET", "/api/v1/demo", false, false, false, false)]
    [InlineData("GET", "/api/v1/public-walls", false, false, false, false)]
    [InlineData("GET", "/api/walls/abc/documents", false, true, false, false)]
    [InlineData("GET", "/api/walls/abc/documents", false, false, true, false)]
    [InlineData("GET", "/login", false, false, false, false)]
    public async Task OnlyAnAnonymousWallRead_IsMarked(string method, string path, bool signedIn, bool kiosk, bool visitor, bool marked)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        http.Request.Path = path;
        if (signedIn)
        {
            http.User = new ClaimsPrincipal(new ClaimsIdentity("test"));
        }

        var context = Substitute.For<IKioskContext>();
        context.IsKiosk.Returns(kiosk);
        context.VisitorExpiresAt.Returns(visitor ? DateTimeOffset.UtcNow.AddHours(1) : null);
        var mark = new AnonymousRequestMark();

        await new AnonymousRequestMiddleware(_ => Task.CompletedTask).InvokeAsync(http, mark, context);

        Assert.Equal(marked, mark.IsMarked);
    }
}
