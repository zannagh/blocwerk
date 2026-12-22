// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>One boulder somebody climbed on in their session; in a gym session one grade they logged, with no boulder.</summary>
internal sealed record SessionLoggedBoulder(Guid? BoulderId, string Name, string? Grade, AttemptType Best, int Tries, int? Laps = null)
{
    /// <summary>The grades logged in a gym since <paramref name="start"/>, last climbed first.</summary>
    public static List<SessionLoggedBoulder> FromGym(IEnumerable<GymAscent> ascents, DateTimeOffset start) => ascents
        .Where(a => a.LoggedAt >= start)
        .GroupBy(a => a.Grade)
        .OrderByDescending(g => g.Max(a => a.LoggedAt))
        .Select(g => new SessionLoggedBoulder(null, g.Key, g.Key, g.MaxBy(a => Rank(a.Type))!.Type, g.Count()))
        .ToList();

    /// <summary>The boulders logged since <paramref name="start"/>, last climbed first.</summary>
    public static List<SessionLoggedBoulder> From(IEnumerable<Attempt> attempts, DateTimeOffset start) => attempts
        .Where(a => a.Timestamp >= start)
        .GroupBy(a => a.BoulderId)
        .OrderByDescending(g => g.Max(a => a.Timestamp))
        .Select(g => (Boulder: g, Best: BestAttempt.Of(g)))
        .Select(b => new SessionLoggedBoulder(b.Boulder.Key, b.Boulder.First().Boulder.Name, b.Best.Grade, b.Best.Type, b.Boulder.Count(), b.Best.Laps))
        .ToList();

    private static int Rank(AttemptType type) => type switch
    {
        AttemptType.Flash => 2,
        AttemptType.Send => 1,
        _ => 0,
    };
}
