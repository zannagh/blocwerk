// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>The daily capture sweep over a scene's shapes.</summary>
internal static class HoldModelSweeps
{
    public static async Task<CaptureSweepResult> RunAsync(HoldModelScene s, ICaptureFileStore? captures = null)
    {
        var folder = Directory.CreateTempSubdirectory("hold-sweep-").FullName;
        var options = new WallCapturePipelineOptions { OrphanGrace = TimeSpan.Zero };
        var result = await new WallCaptureSweeper(
                s.Wall.H.RootContextFactory, captures ?? FileSystemCaptureFileStore.At(folder), options,
                NullLogger<WallCaptureSweeper>.Instance, holdModels: s.Files)
            .SweepAsync(CancellationToken.None);
        if (captures is null)
        {
            Directory.Delete(folder, recursive: true);
        }

        return result;
    }
}
