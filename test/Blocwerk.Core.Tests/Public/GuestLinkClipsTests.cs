// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A clip shows and names who uploaded it, so the share link of a public wall opens none.</summary>
public sealed class GuestLinkClipsTests
{
    private const string Token = "wall-share-token";

    /// <summary>While a wall is being updated its link does not lead to the public page, so the link itself must say nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AShareLink_OpensNoClipOfAPublicWall_AlsoWhileItIsUpdated_AndAMemberStillHasThem(bool updating)
    {
        using var w = await WorldAsync();
        var clip = await w.VideoAsync(w.Hidden);
        var stranger = await w.VisitorBlockingAsync(w.Sharing);
        await using (var db = w.Harness.CreateContext())
        {
            await db.Walls.ExecuteUpdateAsync(s => s.SetProperty(x => x.UnderMaintenance, updating));
        }

        foreach (var videos in new[] { w.VideosForNobody(), w.VideosFor(stranger) })
        {
            Assert.Empty(await videos.GetVideosByShareTokenAsync(w.BoulderId, Token));
            Assert.Null(await ReadOrRefusedAsync(() => videos.GetVideoContentAsync(clip, Token)));
            Assert.Null(await ReadOrRefusedAsync(() => videos.GetThumbnailAsync(clip, Token)));
            Assert.Null(await ReadOrRefusedAsync(() => videos.GetHlsDirectoryAsync(clip, Token)));
        }

        var member = w.VideosFor(w.Sharing);
        Assert.Equal("Theodora Lindqvist", Assert.Single(await member.GetVideosByShareTokenAsync(w.BoulderId, Token)).UploaderName);
        Assert.NotNull(await member.GetVideoContentAsync(clip, Token));
        Assert.NotNull(await member.GetThumbnailAsync(clip, Token));

        // The link of a private wall is a key its members hand out: it opens the clips as before.
        await w.SetPublicAsync(false);
        Assert.Single(await w.VideosForNobody().GetVideosByShareTokenAsync(w.BoulderId, Token));
        Assert.NotNull(await w.VideosForNobody().GetVideoContentAsync(clip, Token));
    }

    /// <summary>The adaptive stream has its own way in.</summary>
    [Fact]
    public async Task AShareLink_OpensNoStreamOfAPublicWall_AndAMemberStillHasIt()
    {
        using var w = await WorldAsync();
        var clip = await w.VideoAsync(w.Hidden);
        await using (var db = w.Harness.CreateContext())
        {
            await db.BetaVideos.ExecuteUpdateAsync(s => s.SetProperty(v => v.HasHls, true));
        }

        Directory.CreateDirectory(w.Harness.BetaStorage.GetHlsDirectory(clip));

        Assert.Null(await ReadOrRefusedAsync(() => w.VideosForNobody().GetHlsDirectoryAsync(clip, Token)));
        Assert.NotNull(await w.VideosFor(w.Sharing).GetHlsDirectoryAsync(clip, Token));
        await w.SetPublicAsync(false);
        Assert.NotNull(await w.VideosForNobody().GetHlsDirectoryAsync(clip, Token));
    }

    // A refusal is an answer without content, by either way the service says no.
    private static async Task<T?> ReadOrRefusedAsync<T>(Func<Task<T?>> read)
        where T : class
    {
        try
        {
            return await read();
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A member who does not share made the boulder and uploads the clip.
    private static async Task<VisitorContentWorld> WorldAsync()
    {
        var w = await VisitorContentWorld.CreateAsync();
        await using var db = w.Harness.CreateContext();
        await db.Users.Where(u => u.Id == w.Hidden.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, "Theodora Lindqvist"));
        await db.Walls.ExecuteUpdateAsync(s => s.SetProperty(x => x.ShareToken, Token));
        return w;
    }
}
