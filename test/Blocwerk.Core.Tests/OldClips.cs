// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Clips from before the cleaning, and what the tests look at of them.</summary>
internal static class OldClips
{
    public static readonly byte[] Bytes = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    public static async Task<Guid> BoulderAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        return await VisitFixture.SeedBoulderAsync(h, h.WallId);
    }

    public static async Task<Guid> AddAsync(WallTestHarness h, Guid? boulder = null)
    {
        var on = boulder ?? await BoulderAsync(h);
        var clip = await h.BetaVideoService.AddVideoAsync(on, Bytes, "video/quicktime", CaptureScenario.TinyJpeg(), "old.mov");
        await ClipStates.PutAsync(h, clip.Id, ClipStates.OldReady);
        return clip.Id;
    }

    public static async Task<BetaVideo> RowAsync(WallTestHarness h, Guid clip)
    {
        await using var db = h.CreateContext();
        return await db.BetaVideos.AsNoTracking().FirstAsync(v => v.Id == clip);
    }

    public static BetaVideoNormalizer Normalizer(WallTestHarness h, FakeTranscoder transcoder, IPushNotificationService? push = null) =>
        new(
            h.RootContextFactory,
            h.BetaStorage,
            transcoder,
            FakeTranscoder.Cleaner(h, transcoder),
            new BlocwerkSettings(),
            NullLogger<BetaVideoNormalizer>.Instance,
            push);

    /// <summary>The store holds this one file, and no temp file is left.</summary>
    public static void AssertOnlyStored(WallTestHarness h, string name)
    {
        var root = Path.GetDirectoryName(h.BetaStorage.ResolvePhysicalPath(name))!;
        Assert.Equal(name, Assert.Single(Directory.GetFiles(root).Select(Path.GetFileName)));
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "tmp")));
    }
}
