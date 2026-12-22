// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// What a run of ffmpeg says about the clip, and what only about the server. The programs are small scripts, so this runs
/// where ffmpeg is not installed.
/// </summary>
public sealed class FfmpegVerdictTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("blocwerk-verdict-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [SkippableTheory]
    [InlineData("echo 'moov atom not found' >&2; exit 1", true)]
    [InlineData("exit 0", true)] // It says all is well, but there is no file.
    [InlineData("echo 'av_interleaved_write_frame(): No space left on device' >&2; exit 1", false)]
    [InlineData("kill -9 $$", false)]
    [InlineData("exit 255", false)]
    [InlineData("exec sleep 30", false)]
    [InlineData(null, false)]
    public async Task OnlyItsOwnNo_IsAboutTheClip(string? script, bool aboutTheClip)
    {
        Skip.If(OperatingSystem.IsWindows(), "the stand-ins are shell scripts");
        var transcoder = Transcoder(script);

        var frame = await Record.ExceptionAsync(() => transcoder.DecodeFrameAsync(Path.Combine(folder, "clip.mp4"), 5, default));
        var copy = await Record.ExceptionAsync(() => transcoder.CopyWithoutMetadataAsync("clip.mp4", Path.Combine(folder, "copy.mp4"), default));

        Assert.Equal((aboutTheClip, aboutTheClip), (frame is VideoRefusedException, copy is VideoRefusedException));
        Assert.NotNull(frame);
        Assert.NotNull(copy);
    }

    [SkippableFact]
    public async Task ADamagedLadder_IsNotClean_AndNoReasonToThrow()
    {
        Skip.If(OperatingSystem.IsWindows(), "the stand-ins are shell scripts");
        await File.WriteAllTextAsync(Path.Combine(folder, "v0_000.ts"), "no video");

        Assert.False(await Transcoder("echo 'Invalid data found when processing input' >&2; exit 1").IsLadderCleanAsync(folder, default));
    }

    [Theory]
    [InlineData(0.4, 0)]
    [InlineData(1.1, 0)]
    [InlineData(5, 1)]
    [InlineData(60, 6)]
    [InlineData(0, 1)]
    public void ThePicture_IsTakenWhereTheClipHasOne(double seconds, double at) =>
        Assert.Equal(at, FfmpegVideoTranscoder.PosterSeekSeconds(seconds));

    private FfmpegVideoTranscoder Transcoder(string? script)
    {
        var tool = Path.Combine(folder, "tool.sh");
        if (script is not null)
        {
            File.WriteAllText(tool, "#!/bin/sh\n" + script + "\n");
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var settings = new BlocwerkSettings();
        settings.BetaVideo.FfmpegPath = tool;
        settings.BetaVideo.FfprobePath = tool;
        settings.BetaVideo.MaxEncodeSeconds = 3;
        return new FfmpegVideoTranscoder(settings, NullLogger<FfmpegVideoTranscoder>.Instance);
    }
}
