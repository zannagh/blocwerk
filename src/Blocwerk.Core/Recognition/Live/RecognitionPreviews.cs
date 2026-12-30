// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// The running recognitions somebody may watch, by wall or training photo: in memory only, never written to a hold or a draft.
/// A restart forgets them, and the pages fall back to their plain text. Who may read one is the caller's check: the same as for
/// the wall or the training photo itself.
/// </summary>
public sealed class RecognitionPreviews(TimeProvider? clock = null, ILogger<RecognitionPreviews>? logger = null)
{
    /// <summary>How long an ended recognition is still answered, so that every reader hears of its end.</summary>
    public static readonly TimeSpan KeptAfterEnd = TimeSpan.FromMinutes(2);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<Guid, RecognitionPreviewRun> runs = new();

    /// <summary>Starts a new attempt on a wall's or training photo's recognition; the one before is no longer shown.</summary>
    /// <param name="subject">The wall or the training project.</param>
    /// <returns>What the recognition reports to. Dispose it: without a result by then, the attempt failed.</returns>
    public RecognitionPreviewRun Begin(Guid subject)
    {
        foreach (var (id, old) in runs)
        {
            if (Over(old))
            {
                runs.TryRemove(new KeyValuePair<Guid, RecognitionPreviewRun>(id, old));
            }
        }

        var run = new RecognitionPreviewRun(subject, time, logger);
        runs[subject] = run;
        return run;
    }

    /// <summary>What a reader has not seen yet, or null when no recognition is running (or was just running) here.</summary>
    /// <param name="subject">The wall or the training project.</param>
    /// <param name="attempt">The attempt the reader knows, or null.</param>
    /// <param name="since">The version the reader has of that attempt.</param>
    /// <returns>The preview; with every hold for a reader of another attempt.</returns>
    public RecognitionPreview? Read(Guid subject, Guid? attempt = null, int since = 0) =>
        runs.TryGetValue(subject, out var run) && !Over(run) ? run.Read(attempt == run.Attempt ? since : 0) : null;

    private bool Over(RecognitionPreviewRun run) => run.EndedAt is { } ended && time.GetUtcNow() - ended > KeptAfterEnd;
}
