// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>Taking out what a recording device wrote into a clip, without converting it.</summary>
public partial class FfmpegVideoTranscoder
{
    /// <summary>What ffmpeg itself writes into the pieces of a ladder when the clip gave it nothing to write.</summary>
    private static readonly HashSet<string> OwnTags = ["service_name=Service01", "service_provider=FFmpeg"];

    /// <summary>Whether the programs in ffprobe's JSON carry nothing but ffmpeg's own names. Static for direct testing.</summary>
    /// <param name="ffprobeJson">The output of <c>-show_programs</c>.</param>
    /// <returns>Whether nothing of the clip's own tags is in it.</returns>
    public static bool HasOnlyOwnTags(string ffprobeJson)
    {
        using var doc = JsonDocument.Parse(ffprobeJson);
        if (!doc.RootElement.TryGetProperty("programs", out var programs) || programs.GetArrayLength() == 0)
        {
            return false;
        }

        return programs.EnumerateArray().All(p => !p.TryGetProperty("tags", out var tags)
            || tags.EnumerateObject().All(t => OwnTags.Contains($"{t.Name}={t.Value}")));
    }

    /// <inheritdoc/>
    public async Task CopyWithoutMetadataAsync(string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        await RunAsync(settings.BetaVideo.FfmpegPath, BetaVideoArguments.CopyWithoutMetadata(inputPath, outputPath), cancellationToken);
        Result(outputPath);
    }

    /// <inheritdoc/>
    public async Task<bool> IsLadderCleanAsync(string ladderDirectory, CancellationToken cancellationToken)
    {
        // One ffmpeg run writes the same tags into every piece, so the first piece of each variant speaks for all.
        var pieces = Directory.Exists(ladderDirectory) ? Directory.GetFiles(ladderDirectory, "*_000.ts") : [];
        foreach (var piece in pieces)
        {
            var args = string.Join(' ', "-v", "error", "-print_format", "json", "-show_programs", Quote(piece));
            try
            {
                if (!HasOnlyOwnTags(await RunAsync(settings.BetaVideo.FfprobePath, args, cancellationToken)))
                {
                    return false;
                }
            }
            catch (VideoRefusedException ex)
            {
                // Damaged: nobody can say it is clean, and it is no loss. The clip's file is another matter.
                logger.LogWarning(ex, "A piece of a beta clip's ladder cannot be read; the ladder goes.");
                return false;
            }
        }

        return pieces.Length > 0;
    }
}
