// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The clean copy against real ffmpeg (skipped where it is not installed), on small files that carry a place in several
/// spots. The bytes are searched, not only the tags ffprobe shows.
/// </summary>
[Trait("Needs", "ffmpeg")]
public sealed class BetaVideoPlaceFfmpegTests : IDisposable
{
    private const string Place = "+48.8583+002.2944/";
    private const string Source = "-f lavfi -i testsrc2=size=320x180:rate=25:duration=3 -f lavfi -i sine=duration=3";
    private const string H264 = "-c:v libx264 -preset ultrafast -pix_fmt yuv420p";
    private const string AppleKeys = "-movflags use_metadata_tags -metadata com.apple.quicktime.location.ISO6709=" + Place;

    private readonly string dir = Directory.CreateTempSubdirectory("blocwerk-place-test-").FullName;
    private readonly FfmpegVideoTranscoder transcoder = new(new BlocwerkSettings(), NullLogger<FfmpegVideoTranscoder>.Instance);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    [SkippableTheory]
    [InlineData("android.mp4", ".mp4", H264 + " -c:a aac")]
    [InlineData("pcm.mov", ".mov", H264 + " -c:a pcm_s16le")]
    [InlineData("iphone.mov", ".mp4", H264 + " -c:a aac " + AppleKeys)]
    [InlineData("chrome.webm", ".webm", "-c:v libvpx -deadline realtime -pix_fmt yuv420p -c:a libopus")]
    public async Task TheCopy_PlaysInFull_AndSaysNowhereWhereItWasFilmed(string name, string container, string codecs)
    {
        Skip.IfNot(ToolsAvailable(), "ffmpeg/ffprobe are not installed");
        var clip = Path.Combine(dir, name);
        await FfmpegAsync(
            $"{Source} {codecs} -metadata location={Place} -metadata title={Place} -metadata comment={Place} "
            + $"-metadata:s:v handler_name={Place} \"{clip}\"");
        Assert.True(HasPlace(clip));

        var copy = Path.Combine(dir, "copy" + container);
        await transcoder.CopyWithoutMetadataAsync(clip, copy, default);

        Assert.False(HasPlace(copy));
        var probe = await transcoder.ProbeAsync(copy, default);
        Assert.InRange(probe.DurationSeconds, 2.9, 3.2);
        Assert.True(probe.HasAudio);
        Assert.NotNull(await transcoder.ExtractPosterAsync(copy, probe.DurationSeconds, default));
    }

    [SkippableTheory]
    [InlineData("", false)]
    [InlineData(BetaVideoArguments.MetadataScrub, true)]
    public async Task ALadder_IsClean_OnlyWithoutTheClipsTitleInItsPieces(string scrub, bool clean)
    {
        Skip.IfNot(ToolsAvailable(), "ffmpeg/ffprobe are not installed");
        var clip = Path.Combine(dir, "clip.mp4");
        await FfmpegAsync($"{Source} {H264} -c:a aac -metadata title={Place} \"{clip}\"");
        await FfmpegAsync(
            $"-i \"{clip}\" -c copy {scrub} -f hls -hls_playlist_type vod "
            + $"-hls_segment_filename \"{Path.Combine(dir, "v0_%03d.ts")}\" \"{Path.Combine(dir, "v0.m3u8")}\"");

        Assert.Equal(clean, !HasPlace(Path.Combine(dir, "v0_000.ts")));
        Assert.Equal(clean, await transcoder.IsLadderCleanAsync(dir, default));
    }

    [Fact]
    public async Task AFolderWithoutALadder_IsNotCalledClean() =>
        Assert.False(await transcoder.IsLadderCleanAsync(Path.Combine(dir, "none"), default));

    [Theory]
    [InlineData("""{"programs":[{"tags":{"service_name":"Service01","service_provider":"FFmpeg"}}]}""", true)]
    [InlineData("""{"programs":[{"tags":{"service_name":"At home","service_provider":"FFmpeg"}}]}""", false)]
    [InlineData("""{"programs":[]}""", false)]
    [InlineData("{}", false)]
    public void OnlyFfmpegsOwnNames_AreClean(string json, bool clean) => Assert.Equal(clean, FfmpegVideoTranscoder.HasOnlyOwnTags(json));

    private static bool HasPlace(string file)
    {
        var bytes = File.ReadAllBytes(file).AsSpan();
        return bytes.IndexOf(Encoding.ASCII.GetBytes("48.8583")) >= 0 || bytes.IndexOf(Encoding.ASCII.GetBytes("loci")) >= 0;
    }

    private static bool ToolsAvailable()
    {
        try
        {
            foreach (var tool in new[] { "ffmpeg", "ffprobe" })
            {
                using var p = Process.Start(new ProcessStartInfo(tool, "-version") { RedirectStandardOutput = true, UseShellExecute = false })!;
                p.StandardOutput.ReadToEnd();
                p.WaitForExit();
            }

            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    private static async Task FfmpegAsync(string arguments)
    {
        var start = new ProcessStartInfo("ffmpeg", "-y -hide_banner -loglevel error " + arguments) { RedirectStandardError = true, UseShellExecute = false };
        using var p = Process.Start(start)!;
        var error = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        Assert.True(p.ExitCode == 0, error);
    }
}
