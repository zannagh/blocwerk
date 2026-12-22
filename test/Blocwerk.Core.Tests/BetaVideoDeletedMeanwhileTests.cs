// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A clip deleted while a new file is made for it: nothing of it stays in the store.</summary>
public sealed class BetaVideoDeletedMeanwhileTests
{
    [Fact]
    public async Task DuringAConversion_TheNewFileAndTheLadderGoToo()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        var transcoder = new FakeTranscoder { OnPoster = () => h.BetaVideoService.DeleteVideoAsync(clip) };

        var outcome = await OldClips.Normalizer(h, transcoder).ProcessAsync(clip, default);

        Assert.Equal((BetaVideoNormalizeOutcome.Skipped, 1), (outcome, transcoder.HlsCalls));
        AssertStoreIsEmpty(h);
    }

    [Fact]
    public async Task DuringAConversionThatThenFails_TheLadderGoesToo()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        var transcoder = new FakeTranscoder
        {
            OnPoster = async () =>
            {
                await h.BetaVideoService.DeleteVideoAsync(clip);
                throw new IOException("disk");
            },
        };

        await OldClips.Normalizer(h, transcoder).ProcessAsync(clip, default);

        AssertStoreIsEmpty(h);
    }

    [Fact]
    public async Task DuringTheCleaning_TheCopyGoesToo()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        var transcoder = new FakeTranscoder { OnPoster = () => h.BetaVideoService.DeleteVideoAsync(clip) };

        Assert.Equal(BetaVideoCleanOutcome.NotNeeded, await FakeTranscoder.Cleaner(h, transcoder).CleanAsync(clip, default));

        AssertStoreIsEmpty(h);
    }

    [Fact]
    public async Task AFileItsRowNames_IsNeverDropped()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        var name = (await OldClips.RowAsync(h, clip)).StoragePath!;

        Assert.False(await BetaVideoLeftovers.DropUnnamedAsync(
            h.RootContextFactory, h.BetaStorage, clip, name, NullLogger.Instance));

        OldClips.AssertOnlyStored(h, name);
    }

    private static void AssertStoreIsEmpty(WallTestHarness h)
    {
        var root = Path.GetDirectoryName(h.BetaStorage.GetHlsDirectory(Guid.NewGuid()))!;
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        Assert.Equal(["tmp"], Directory.GetDirectories(root).Select(Path.GetFileName));
    }
}
