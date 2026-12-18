// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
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
using SkiaSharp;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A public wall with people for the visitor avatar route: two who do not share their info, one who does, one on the
/// hidden list, and a member of another wall, all with the same picture; one visit token.
/// </summary>
internal sealed class VisitorScene : IDisposable
{
    private VisitKey? visit;

    private VisitorScene(WallTestHarness harness)
    {
        Harness = harness;
        Site = new VisitorSite(harness);
    }

    public WallTestHarness Harness { get; }

    public VisitorSite Site { get; }

    public Guid WallId => Harness.WallId;

    public byte[] Picture { get; } = ExifJpeg.Build(TestImages.Noise(600, 600));

    public User Hidden { get; private set; } = null!;

    public User AlsoHidden { get; private set; } = null!;

    public User Sharing { get; private set; } = null!;

    public User Listed { get; private set; } = null!;

    public Guid OtherWallId { get; private set; }

    public Guid OtherWallMember { get; private set; }

    public string Token { get; private set; } = string.Empty;

    public static async Task<VisitorScene> CreateAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var s = new VisitorScene(h);
        s.Hidden = await MemberAsync(h, "hidden@test", s.Picture, shares: false);
        s.AlsoHidden = await MemberAsync(h, "also-hidden@test", s.Picture, shares: false);
        s.Sharing = await MemberAsync(h, "sharing@test", s.Picture, shares: true);
        s.Listed = await MemberAsync(h, "listed@test", s.Picture, shares: true);
        ((TestRootDbContextFactory)h.RootContextFactory).HiddenAccountIds = [s.Listed.Id];
        (s.OtherWallId, s.OtherWallMember) = await OtherWallMemberAsync(h, s.Picture);
        await s.SetPublicAsync(h.WallId, true);
        s.Token = s.Site.Keys.Issue(h.WallId);
        s.visit = s.Site.Keys.Open(s.Token, h.WallId);
        return s;
    }

    /// <summary>This visit's handle of a person.</summary>
    public string Handle(Guid userId) => VisitorIdentities.HandleOf(visit!, userId);

    /// <summary>The route's answer for a person in this visit.</summary>
    public Task<VisitorServed?> GetAsync(Guid userId) => Site.GetAsync(WallId, Token, Handle(userId));

    public void Dispose() => Harness.Dispose();

    public static async Task<User> MemberAsync(
        WallTestHarness h, string identifier, byte[]? avatar, bool shares, Action<User>? configure = null)
    {
        var user = await h.AddMemberAsync(identifier, WallRole.Member);
        await using var db = h.CreateContext();
        var row = await db.Users.FirstAsync(u => u.Id == user.Id);
        (row.AvatarImage, row.AvatarContentType, row.SharesInfoOnPublicWalls) = (avatar, avatar is null ? null : "image/jpeg", shares);
        configure?.Invoke(row);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<(Guid WallId, Guid UserId)> OtherWallMemberAsync(WallTestHarness h, byte[] avatar)
    {
        await using var db = h.CreateContext();
        var stranger = new User { Identifier = "elsewhere@test", DisplayName = "Elsewhere", AvatarImage = avatar, AvatarContentType = "image/jpeg" };
        var wall = new Wall { Name = "Elsewhere", OwnerId = stranger.Id };
        db.Users.Add(stranger);
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = stranger.Id, Role = WallRole.Admin });
        await db.SaveChangesAsync();
        return (wall.Id, stranger.Id);
    }

    public async Task SetPublicAsync(Guid wallId, bool isPublic)
    {
        await using var db = Harness.CreateContext();
        (await db.Walls.FirstAsync(w => w.Id == wallId)).IsPublic = isPublic;
        await db.SaveChangesAsync();
    }
}
