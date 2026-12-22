// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// The share-token reads moved into <see cref="WallReadGrants"/> send the SQL they sent when each site compared the token
/// by hand. Each case builds the hand-written form (as the site had it before) and the helper form, and compares the text.
/// </summary>
public sealed class WallReadGrantQueryTests
{
    private static readonly Guid WallId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid BoulderId = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    [Fact]
    public void WallByTokenAlone_IsTheHandWrittenQuery()
    {
        using var db = NewContext();
        string? shareToken = "tok";

        Assert.Equal(
            db.Walls.Where(w => w.ShareToken == shareToken).ToQueryString(),
            db.Walls.SharedWith(shareToken).ToQueryString());
    }

    [Fact]
    public void WallByIdAndToken_IsTheHandWrittenQuery()
    {
        using var db = NewContext();
        var wallId = WallId;
        string? shareToken = "tok";

        Assert.Equal(
            db.Walls.Where(w => w.Id == wallId && w.ShareToken == shareToken).ToQueryString(),
            db.Walls.SharedWith(wallId, shareToken).ToQueryString());
    }

    [Fact]
    public void BoulderOfASharedWall_IsTheHandWrittenQuery()
    {
        using var db = NewContext();
        var boulderId = BoulderId;
        string? shareToken = "tok";

        Assert.Equal(
            db.Boulders.Where(b => b.Id == boulderId && b.Wall.ShareToken == shareToken && !b.IsDraft).ToQueryString(),
            db.Boulders.Where(b => b.Id == boulderId).OnSharedWall(shareToken).ToQueryString());
    }

    [Fact]
    public void BoulderListOfASharedWall_IsTheHandWrittenQuery()
    {
        using var db = NewContext();
        string? shareToken = "tok";

        Assert.Equal(
            db.Boulders.Where(b => b.Wall.ShareToken == shareToken && !b.IsDraft).ToQueryString(),
            db.Boulders.OnSharedWall(shareToken).ToQueryString());
    }

    [Fact]
    public void VideosOfASharedWall_AreTheHandWrittenQueries()
    {
        using var db = NewContext();
        var boulderId = BoulderId;
        string? shareToken = "tok";

        // Beyond the hand-written form: only what is converted and known to be clean.
        var clean = db.BetaVideos.Where(v => v.EncodingStatus == BetaVideoEncodingStatus.Ready && v.MetadataRemovedAt != null);
        Assert.Equal(
            clean.Where(v => v.Boulder.Wall.ShareToken == shareToken && !v.Boulder.IsDraft).ToQueryString(),
            db.BetaVideos.OnSharedWall(shareToken).ToQueryString());
        Assert.Equal(
            db.BetaVideos.Where(v => v.BoulderId == boulderId && v.EncodingStatus == BetaVideoEncodingStatus.Ready
                && v.MetadataRemovedAt != null && v.Boulder.Wall.ShareToken == shareToken && !v.Boulder.IsDraft).ToQueryString(),
            db.BetaVideos.Where(v => v.BoulderId == boulderId).OnSharedWall(shareToken).ToQueryString());
    }

    private static BlocwerkDbContext NewContext() => new(
        new DbContextOptionsBuilder<BlocwerkDbContext>()
            .UseNpgsql("Host=localhost;Database=blocwerk;Username=blocwerk;Password=blocwerk")
            .Options);
}
