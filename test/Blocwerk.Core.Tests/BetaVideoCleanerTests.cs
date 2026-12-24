// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests;

/// <summary>Freeing one clip of its metadata without converting it: the swap, and what makes it give up.</summary>
public sealed class BetaVideoCleanerTests
{
    [Fact]
    public async Task AnOldClip_IsSwappedForItsCleanCopy_AndTheOldFileGoes()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        var before = await OldClips.RowAsync(h, clip);

        Assert.Equal(BetaVideoCleanOutcome.Cleaned, await FakeTranscoder.Cleaner(h, new FakeTranscoder()).CleanAsync(clip, default));

        var row = await OldClips.RowAsync(h, clip);
        Assert.NotNull(row.MetadataRemovedAt);
        Assert.Equal((BetaVideoEncodingStatus.Ready, "video/mp4", 3L), (row.EncodingStatus, row.ContentType, row.SizeBytes));
        Assert.Equal([0x0A, 0x0B, 0x0C], row.Thumbnail!);
        Assert.Equal(SHA256.HashData(row.Thumbnail!), row.ThumbnailSha256);
        Assert.Equal(FakeTranscoder.Copied, (await h.BetaVideoService.GetVideoContentAsync(clip))!.Data);
        OldClips.AssertOnlyStored(h, row.StoragePath!);
        Assert.NotEqual(before.StoragePath, row.StoragePath);
    }

    [Fact]
    public async Task AFailedConversion_LeavesACleanCopy_NotTheOriginal()
    {
        using var h = new WallTestHarness();
        var clip = (await h.BetaVideoService.AddVideoAsync(await OldClips.BoulderAsync(h), OldClips.Bytes, "video/mp4", null, "a.mp4")).Id;

        var outcome = await OldClips.Normalizer(h, new FakeTranscoder { ThrowOnEncode = true }).ProcessAsync(clip, default);

        Assert.Equal(BetaVideoNormalizeOutcome.Failed, outcome);
        var row = await OldClips.RowAsync(h, clip);
        Assert.Equal((BetaVideoEncodingStatus.Failed, true), (row.EncodingStatus, row.MetadataRemovedAt is not null));
        Assert.Equal(FakeTranscoder.Copied, (await h.BetaVideoService.GetVideoContentAsync(clip))!.Data);
    }

    [Fact]
    public async Task AConversionThatFailsLater_KeepsTheCleanFileAndItsMark()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        await OldClips.Normalizer(h, new FakeTranscoder()).ProcessAsync(clip, default);
        var converted = await OldClips.RowAsync(h, clip);

        await OldClips.Normalizer(h, new FakeTranscoder { ThrowOnEncode = true }).ProcessAsync(clip, default);

        var row = await OldClips.RowAsync(h, clip);
        Assert.NotNull(converted.MetadataRemovedAt);
        Assert.Equal((converted.StoragePath, converted.MetadataRemovedAt), (row.StoragePath, row.MetadataRemovedAt));
    }

    [Theory]
    [InlineData("refused")]
    [InlineData("shorter")]
    [InlineData("does not play")]
    public async Task ACopyThatIsNoGood_LeavesTheOldFile_ForItsUploaderOnly(string how)
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        var before = await OldClips.RowAsync(h, clip);
        var transcoder = how switch
        {
            "refused" => new FakeTranscoder { ThrowOnCopy = true },
            "shorter" => new FakeTranscoder { CopySeconds = 2 },
            _ => new FakeTranscoder { Poster = null },
        };

        Assert.Equal(BetaVideoCleanOutcome.Refused, await FakeTranscoder.Cleaner(h, transcoder).CleanAsync(clip, default));

        var row = await OldClips.RowAsync(h, clip);
        Assert.Equal((before.StoragePath, false), (row.StoragePath, row.MembersKeepUncleaned));
        Assert.Null(row.MetadataRemovedAt);
        OldClips.AssertOnlyStored(h, before.StoragePath!);
    }

    [Fact]
    public async Task TheServersOwnTrouble_TakesNoClipFromTheMembers()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        Exception[] troubles =
        [
            new InvalidOperationException("Could not start 'ffmpeg'.", new IOException()),
            new InvalidOperationException("An exception has been raised that is likely due to a transient failure."),
            new IOException("disk"),
        ];

        foreach (var trouble in troubles)
        {
            foreach (var transcoder in new[] { new FakeTranscoder { CopyError = trouble }, new FakeTranscoder { FrameError = trouble } })
            {
                Assert.Equal(BetaVideoCleanOutcome.Postponed, await FakeTranscoder.Cleaner(h, transcoder).CleanAsync(clip, default));
                Assert.True((await OldClips.RowAsync(h, clip)).MembersKeepUncleaned);
            }
        }
    }

    [Fact]
    public async Task AStoreThatIsNotThere_TakesNoClipFromTheMembers()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        File.Delete(h.BetaStorage.ResolvePhysicalPath((await OldClips.RowAsync(h, clip)).StoragePath!)!);

        Assert.Equal(BetaVideoCleanOutcome.Postponed, await FakeTranscoder.Cleaner(h, new FakeTranscoder()).CleanAsync(clip, default));

        Assert.True((await OldClips.RowAsync(h, clip)).MembersKeepUncleaned);
    }

    [Fact]
    public async Task CodecsMp4DoesNotTake_GoIntoAContainerThatDoes()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        var transcoder = new FakeTranscoder { RefusedContainer = ".mp4", Probe = new(5, "vp8", "opus", "yuv420p", true) };

        await FakeTranscoder.Cleaner(h, transcoder).CleanAsync(clip, default);

        var row = await OldClips.RowAsync(h, clip);
        Assert.Equal(("video/webm", ".webm"), (row.ContentType, Path.GetExtension(row.StoragePath)));
        OldClips.AssertOnlyStored(h, row.StoragePath!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOldLadder_StaysOnlyWhenItsPiecesAreClean(bool clean)
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        await OldClips.Normalizer(h, new FakeTranscoder()).ProcessAsync(clip, default);
        await ClipStates.PutAsync(h, clip, ClipStates.OldReady);

        await FakeTranscoder.Cleaner(h, new FakeTranscoder { LadderIsClean = clean }).CleanAsync(clip, default);

        Assert.Equal(clean, (await OldClips.RowAsync(h, clip)).HasHls);
        Assert.Equal(clean, Directory.Exists(h.BetaStorage.GetHlsDirectory(clip)));
    }
}
