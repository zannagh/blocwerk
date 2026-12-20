// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A clip of somebody who shares is reached by its id; a block between them and whoever is signed in closes that way too.</summary>
public sealed class PublicVideoBlockTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABlock_InEitherDirection_RefusesTheClipAndItsPoster_ToThatSignedInVisitorOnly(bool visitorBlocks)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Sharing);
        var visitor = await w.VisitorBlockingAsync(w.Hidden);
        var unrelated = await w.VisitorBlockingAsync(w.Hidden);
        await using (var db = w.Harness.CreateContext())
        {
            db.UserBlocks.Add(visitorBlocks
                ? new UserBlock { BlockerId = visitor.Id, BlockedId = w.Sharing.Id }
                : new UserBlock { BlockerId = w.Sharing.Id, BlockedId = visitor.Id });
            await db.SaveChangesAsync();
        }

        Assert.Null(await w.VideosFor(visitor).GetVideoFileAsync(clip));
        Assert.Null(await w.VideosFor(visitor).GetThumbnailAsync(clip));

        // Nobody signed in and somebody else signed in are served as before.
        Assert.NotNull(await w.VideosForNobody().GetVideoFileAsync(clip));
        Assert.NotNull(await w.VideosForNobody().GetThumbnailAsync(clip));
        Assert.NotNull(await w.VideosFor(unrelated).GetVideoFileAsync(clip));
        Assert.NotNull(await w.VideosFor(unrelated).GetThumbnailAsync(clip));
    }
}
