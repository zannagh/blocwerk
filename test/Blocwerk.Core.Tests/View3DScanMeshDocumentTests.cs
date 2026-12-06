// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.ScanView;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A 3D document that lists the wall's scan mesh (a member's) is served only to a caller who may see scan imagery: a
/// share link or a guest who learns its sha gets the route's 404, as for any document they may not have.
/// </summary>
public sealed class View3DScanMeshDocumentTests : IDisposable
{
    private readonly View3DDocumentFixture f = new();

    public void Dispose() => f.Dispose();

    [Fact]
    public async Task TheMeshDocument_ServesAMember_ButNotAShareLinkOrAGuest()
    {
        await f.Assets.SeedAsync();
        var mesh = new ScanViewMesh(new string('a', 64), 8, 8, [new ScanViewChunk(new string('b', 64), 2, [0, 0, 0], [1, 1, 1])]);
        var sha = f.Store.Publish(View3DDocumentFixture.ViewOf(f.WallId) with { ScanMesh = mesh }).Sha;

        Assert.Equal(StatusCodes.Status200OK, (await f.GetAsync(f.WallId, sha)).Response.StatusCode);

        f.Assets.Caller = null;
        Assert.Equal(StatusCodes.Status404NotFound, (await f.GetAsync(f.WallId, sha, query: "?token=" + AssetRouteFixture.ShareToken)).Response.StatusCode);

        f.Assets.Caller = await AddGuestAsync();
        Assert.Equal(StatusCodes.Status404NotFound, (await f.GetAsync(f.WallId, sha)).Response.StatusCode);
    }

    [Fact]
    public async Task TheSplatDocument_StillServesAShareLink()
    {
        var sha = await f.SeedAsync();

        f.Assets.Caller = null;
        Assert.Equal(StatusCodes.Status200OK, (await f.GetAsync(f.WallId, sha, query: "?token=" + AssetRouteFixture.ShareToken)).Response.StatusCode);
    }

    private async Task<User> AddGuestAsync()
    {
        var guest = new User { Identifier = "guest@test", DisplayName = "Guest" };
        await using var db = f.Assets.Harness.CreateContext();
        db.Users.Add(guest);
        db.WallMembers.Add(new WallMember { WallId = f.WallId, UserId = guest.Id, Role = WallRole.Guest });
        await db.SaveChangesAsync();
        return guest;
    }
}
