// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Gyms;

/// <summary>How climbs logged by grade in a gym enter a person's rating and their activity rows.</summary>
internal static class GymAscentStats
{
    /// <summary>
    /// The score of every send and flash. A climb logged by grade has no identity, so each one counts: two sends of 6B
    /// are two climbs, where a boulder sent twice counts once.
    /// </summary>
    public static List<int> SendScores(IEnumerable<GymAscent> ascents) =>
        ascents.Where(a => a.Type >= AttemptType.Send)
            .Select(a => GradeScoring.GetScore(a.Grade, a.Type == AttemptType.Flash))
            .Where(s => s > 0)
            .ToList();

    /// <summary>One row per grade, named by it: the best result and how many climbs of that grade were logged.</summary>
    public static IEnumerable<BoulderAttemptSummary> Rows(IEnumerable<GymAscent> ascents) =>
        ascents.GroupBy(a => a.Grade)
            .OrderByDescending(g => GradeScoring.GetScore(g.Key, false))
            .Select(g => new BoulderAttemptSummary(g.Key, g.Key, g.Max(a => a.Type), g.Count()));
}
