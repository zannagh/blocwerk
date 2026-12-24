// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>What the two session bodies of <c>PUT /api/v1/me/training/.../by-key/{key}</c> share.</summary>
public abstract class TrainingTotalsRequest
{
    /// <summary>The longest time between the first and the last set of one session.</summary>
    private static readonly TimeSpan LongestSession = TimeSpan.FromHours(24);

    /// <summary>
    /// Counts up with every change of the session (a set, the weight), from 1. A state with a number that is not higher than
    /// the saved one's changes nothing, so an earlier send that arrives late does no harm.
    /// </summary>
    public int Revision { get; set; }

    /// <summary>The added weight of the whole session.</summary>
    public double AdditionalWeightKg { get; set; }

    /// <summary>How many sets are finished so far.</summary>
    public int Sets { get; set; }

    /// <summary>When the first set was finished; omitted means with the last.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>When the last set was finished; omitted means now, and so does a time still to come.</summary>
    public DateTimeOffset? LastSetAt { get; set; }

    /// <summary>What is wrong with the number or the times; null when nothing is.</summary>
    /// <param name="first">When the first set was finished.</param>
    /// <param name="last">When the last one was.</param>
    /// <returns>The refusal.</returns>
    public string? Read(out DateTimeOffset first, out DateTimeOffset last)
    {
        last = LastSetAt ?? DateTimeOffset.UtcNow;
        first = StartedAt ?? last;
        if (Revision <= 0)
        {
            return "revision must be positive.";
        }

        if (last < DateTimeOffset.UnixEpoch || first < DateTimeOffset.UnixEpoch)
        {
            return "The date of its sets cannot be right.";
        }

        return last - first > LongestSession ? "Its first and last set must be at most 24 hours apart." : null;
    }
}
