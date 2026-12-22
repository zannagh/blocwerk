// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>ffmpeg or ffprobe could not be started: says something about the server, nothing about the clip.</summary>
/// <param name="tool">The program.</param>
/// <param name="inner">Why it did not start.</param>
public sealed class VideoToolMissingException(string tool, Exception inner)
    : InvalidOperationException($"Could not start '{tool}'. Is ffmpeg installed in the runtime image?", inner);
