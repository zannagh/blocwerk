// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// ffmpeg or ffprobe ran to its end and cannot do it with this file: says something about the clip. Whatever is the server's
/// trouble (no such program, a full disk, the time limit, a killed process) is any other exception.
/// </summary>
/// <param name="message">What it said.</param>
public sealed class VideoRefusedException(string message) : InvalidOperationException(message)
{
    // 128 + the signal for a process killed from outside (by hand, or for want of memory); ffmpeg's own code for that is 255.
    private static readonly int[] KilledCodes = [130, 137, 143, 255];

    private static readonly string[] ServerTroubles =
    [
        "No space left", "Cannot allocate memory", "Input/output error", "Permission denied", "No such file or directory", "Too many open files",
    ];

    /// <summary>What a run that ended with <paramref name="exitCode"/> means.</summary>
    /// <param name="tool">The program.</param>
    /// <param name="exitCode">Its exit code, not 0.</param>
    /// <param name="errors">What it wrote to its error output.</param>
    /// <returns>A <see cref="VideoRefusedException"/>, or a plain exception when the server is at fault.</returns>
    public static InvalidOperationException Of(string tool, int exitCode, string errors)
    {
        var message = $"'{tool}' failed ({exitCode}): {errors}";
        return KilledCodes.Contains(exitCode) || ServerTroubles.Any(t => errors.Contains(t, StringComparison.OrdinalIgnoreCase))
            ? new InvalidOperationException(message)
            : new VideoRefusedException(message);
    }
}
