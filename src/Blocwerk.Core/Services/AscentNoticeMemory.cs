// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// Which ascents (and, in a memory of their own, grade votes) the setters were told about in the last day, so a climb
/// deleted and logged again is not announced twice, nor a vote changed back and forth.
/// Only in memory: after a restart such a climb may be announced once more. A repeat that is still stored is held back by
/// the stored attempts (<see cref="AttemptService"/>), restart or not.
/// </summary>
/// <param name="clock">The clock.</param>
/// <param name="window">How long a notice is remembered; <see cref="Window"/> when left out.</param>
internal sealed class AscentNoticeMemory(TimeProvider clock, TimeSpan? window = null)
{
    /// <summary>How long an announced ascent is remembered.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(1);

    private readonly Dictionary<(Guid BoulderId, Guid UserId), DateTimeOffset> told = [];

    /// <summary>Takes note of an ascent about to be announced.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="userId">Who climbed it.</param>
    /// <returns>False when it was announced within <see cref="Window"/>.</returns>
    public bool TryClaim(Guid boulderId, Guid userId)
    {
        lock (told)
        {
            var now = clock.GetUtcNow();
            foreach (var old in told.Where(t => now - t.Value >= (window ?? Window)).Select(t => t.Key).ToList())
            {
                told.Remove(old);
            }

            return told.TryAdd((boulderId, userId), now);
        }
    }
}
