// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Tests;

/// <summary>The pass over the clips from before the cleaning, and the count of files no clip refers to.</summary>
public sealed class BetaVideoCleaningPassTests
{
    [Fact]
    public async Task StoppedInTheMiddle_ItGoesOnAfterARestart_AndNoClipIsHalfDone()
    {
        using var h = new WallTestHarness();
        var boulder = await OldClips.BoulderAsync(h);
        var first = await OldClips.AddAsync(h, boulder);
        var second = await OldClips.AddAsync(h, boulder);
        var before = await OldClips.RowAsync(h, second);

        using var stop = new CancellationTokenSource();
        var transcoder = new FakeTranscoder();
        var worker = Worker(h, transcoder, new ListLogger());
        Assert.True(await worker.CleanNextAsync(stop.Token));
        transcoder.OnCopy = stop.Cancel;
        Assert.False(await worker.CleanNextAsync(stop.Token));

        Assert.NotNull((await OldClips.RowAsync(h, first)).MetadataRemovedAt);
        var interrupted = await OldClips.RowAsync(h, second);
        Assert.Equal((before.StoragePath, true), (interrupted.StoragePath, interrupted.MembersKeepUncleaned));
        Assert.Equal(OldClips.Bytes, (await h.BetaVideoService.GetVideoContentAsync(second))!.Data);

        var restarted = Worker(h, new FakeTranscoder(), new ListLogger());
        Assert.True(await restarted.CleanNextAsync(default));
        Assert.False(await restarted.CleanNextAsync(default));
        Assert.NotNull((await OldClips.RowAsync(h, second)).MetadataRemovedAt);
    }

    [Fact]
    public async Task ItTriesEachClipOnce_LeavesWaitingOnesAlone_AndSaysOnceWhatCameOfIt()
    {
        using var h = new WallTestHarness();
        var boulder = await OldClips.BoulderAsync(h);
        await OldClips.AddAsync(h, boulder);
        await OldClips.AddAsync(h, boulder);
        await OldClips.AddAsync(h, boulder);
        var waiting = (await h.BetaVideoService.AddVideoAsync(boulder, OldClips.Bytes, "video/mp4", null, "new.mp4")).Id;
        var log = new ListLogger();
        var transcoder = new FakeTranscoder();
        var worker = Worker(h, transcoder, log);

        Assert.True(await worker.CleanNextAsync(default));
        transcoder.ThrowOnCopy = true;
        Assert.True(await worker.CleanNextAsync(default));
        transcoder.CopyError = new InvalidOperationException("Could not start 'ffmpeg'.");
        Assert.True(await worker.CleanNextAsync(default));
        Assert.False(await worker.CleanNextAsync(default));
        Assert.False(await worker.CleanNextAsync(default));

        Assert.Equal("Old beta clips: 1 cleaned, 1 failed (for their uploader only), 1 left for the next start. 0 files in the store belong to no clip.", Assert.Single(log.Lines));
        Assert.Null((await OldClips.RowAsync(h, waiting)).MetadataRemovedAt);
    }

    [Fact]
    public async Task FilesNoClipRefersTo_AreCountedAfterADay_AndNoneIsDeleted()
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        await OldClips.Normalizer(h, new FakeTranscoder()).ProcessAsync(clip, default);
        var root = Path.GetDirectoryName(h.BetaStorage.GetHlsDirectory(clip))!;
        var lost = Path.Combine(root, $"{Guid.NewGuid():N}.mov");
        await File.WriteAllBytesAsync(lost, OldClips.Bytes);
        await File.WriteAllBytesAsync(Path.Combine(root, "readme.txt"), OldClips.Bytes);
        var lostLadder = Directory.CreateDirectory(h.BetaStorage.GetHlsDirectory(Guid.NewGuid())).FullName;
        var log = new ListLogger();

        await Worker(h, new FakeTranscoder(), log).CleanNextAsync(default);
        Assert.Empty(log.Lines); // Too new to tell.

        File.SetLastWriteTimeUtc(lost, DateTime.UtcNow.AddDays(-2));
        Directory.SetLastWriteTimeUtc(lostLadder, DateTime.UtcNow.AddDays(-2));
        await Worker(h, new FakeTranscoder(), log).CleanNextAsync(default);

        Assert.EndsWith("2 files in the store belong to no clip.", Assert.Single(log.Lines));
        Assert.Equal((true, true), (File.Exists(lost), Directory.Exists(lostLadder)));
    }

    private static BetaVideoNormalizationService Worker(WallTestHarness h, FakeTranscoder transcoder, ILogger<BetaVideoNormalizationService> log) =>
        new(
            h.RootContextFactory,
            OldClips.Normalizer(h, transcoder),
            FakeTranscoder.Cleaner(h, transcoder),
            new BetaVideoNormalizationSignal(),
            log);

    private sealed class ListLogger : ILogger<BetaVideoNormalizationService>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }
}
