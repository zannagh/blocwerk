// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A stand-in for ffmpeg: writes fixed bytes, or fails where a test asks for it.</summary>
internal sealed class FakeTranscoder : IVideoTranscoder
{
    /// <summary>What a converted clip reads as.</summary>
    public static readonly byte[] Encoded = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06];

    /// <summary>What a clip freed of its metadata reads as.</summary>
    public static readonly byte[] Copied = [0x07, 0x08, 0x09];

    private readonly HashSet<string> copies = [];

    public VideoProbeResult Probe { get; set; } = new(5, "hevc", "aac", "yuv420p", true);

    public bool ThrowOnEncode { get; set; }

    public bool ThrowOnHls { get; set; }

    /// <summary>ffmpeg refuses to copy the clip, into any container.</summary>
    public bool ThrowOnCopy { get; set; }

    /// <summary>What copying throws instead, when something else than the clip is at fault.</summary>
    public Exception? CopyError { get; set; }

    /// <summary>What decoding a picture throws.</summary>
    public Exception? FrameError { get; set; }

    /// <summary>A container the clip's codecs do not fit in.</summary>
    public string? RefusedContainer { get; set; }

    /// <summary>How long a copy reads; as long as its source by default.</summary>
    public double? CopySeconds { get; set; }

    public bool LadderIsClean { get; set; }

    /// <summary>Runs before a copy is written.</summary>
    public Action? OnCopy { get; set; }

    /// <summary>Runs while the new file is ready, but not stored yet.</summary>
    public Func<Task>? OnPoster { get; set; }

    /// <summary>Poster bytes the fake returns; null models a failed (non-throwing) poster grab.</summary>
    public byte[]? Poster { get; set; } = [0x0A, 0x0B, 0x0C];

    public int RemuxCalls { get; private set; }

    public int TranscodeCalls { get; private set; }

    public int HlsCalls { get; private set; }

    public int PosterCalls { get; private set; }

    /// <summary>A cleaner over the harness's clips and store.</summary>
    public static BetaVideoCleaner Cleaner(WallTestHarness h, IVideoTranscoder transcoder) =>
        new(h.RootContextFactory, h.BetaStorage, transcoder, NullLogger<BetaVideoCleaner>.Instance);

    public Task<VideoProbeResult> ProbeAsync(string inputPath, CancellationToken cancellationToken) =>
        Task.FromResult(CopySeconds is { } seconds && copies.Contains(inputPath) ? Probe with { DurationSeconds = seconds } : Probe);

    public async Task CopyWithoutMetadataAsync(string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        OnCopy?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        if (CopyError is not null)
        {
            throw CopyError;
        }

        if (ThrowOnCopy || Path.GetExtension(outputPath) == RefusedContainer)
        {
            throw new VideoRefusedException("ffmpeg failed (fake).");
        }

        copies.Add(outputPath);
        await File.WriteAllBytesAsync(outputPath, Copied, cancellationToken);
    }

    public Task<bool> IsLadderCleanAsync(string ladderDirectory, CancellationToken cancellationToken) => Task.FromResult(LadderIsClean);

    public async Task<VideoTranscodeResult> RemuxAsync(string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        RemuxCalls++;
        return await WriteAsync(outputPath, cancellationToken);
    }

    public async Task<VideoTranscodeResult> TranscodeAsync(string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        TranscodeCalls++;
        if (ThrowOnEncode)
        {
            throw new InvalidOperationException("ffmpeg failed (fake).");
        }

        return await WriteAsync(outputPath, cancellationToken);
    }

    public async Task TranscodeHlsAsync(string inputPath, string outputDirectory, VideoProbeResult probe, CancellationToken cancellationToken)
    {
        HlsCalls++;
        if (ThrowOnHls)
        {
            throw new InvalidOperationException("ffmpeg HLS failed (fake).");
        }

        // Stand in for a real ladder: a master + one variant playlist + one segment so the commit and
        // the serving path have real files to move and resolve.
        Directory.CreateDirectory(outputDirectory);
        await File.WriteAllTextAsync(Path.Combine(outputDirectory, "master.m3u8"), "#EXTM3U\nv0.m3u8\n", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outputDirectory, "v0.m3u8"), "#EXTM3U\nv0_000.ts\n", cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(outputDirectory, "v0_000.ts"), Encoded, cancellationToken);
    }

    public async Task<byte[]?> ExtractPosterAsync(string normalizedMp4Path, double durationSeconds, CancellationToken cancellationToken)
    {
        PosterCalls++;
        await (OnPoster?.Invoke() ?? Task.CompletedTask);
        return Poster;
    }

    public async Task<byte[]> DecodeFrameAsync(string normalizedMp4Path, double durationSeconds, CancellationToken cancellationToken)
    {
        var picture = await ExtractPosterAsync(normalizedMp4Path, durationSeconds, cancellationToken);
        if (FrameError is not null)
        {
            throw FrameError;
        }

        return picture ?? throw new VideoRefusedException("No picture (fake).");
    }

    private static async Task<VideoTranscodeResult> WriteAsync(string outputPath, CancellationToken ct)
    {
        await File.WriteAllBytesAsync(outputPath, Encoded, ct);
        return new VideoTranscodeResult(Encoded.Length, "video/mp4");
    }
}
