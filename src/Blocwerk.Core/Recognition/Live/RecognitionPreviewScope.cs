// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// The preview the recognition calls of the current flow report to. Open for a new wall's first photo and a training photo,
/// the two that somebody watches; every other flow has none and runs as if there were no previews.
/// </summary>
internal static class RecognitionPreviewScope
{
    private static readonly AsyncLocal<RecognitionPreviewRun?> Ambient = new();

    /// <summary>Gets the preview of the current flow, or null.</summary>
    public static RecognitionPreviewRun? Current => Ambient.Value;

    /// <summary>Lets the rest of the calling async method, and what it calls, report to <paramref name="run"/>.</summary>
    public static void Open(RecognitionPreviewRun? run) => Ambient.Value = run;
}
