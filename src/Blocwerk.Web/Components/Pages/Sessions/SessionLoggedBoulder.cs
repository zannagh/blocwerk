// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>One boulder somebody climbed on in their session.</summary>
internal sealed record SessionLoggedBoulder(Guid BoulderId, string Name, string? Grade, AttemptType Best, int Tries)
{
    /// <summary>The boulders logged since <paramref name="start"/>, last climbed first.</summary>
    public static List<SessionLoggedBoulder> From(IEnumerable<Attempt> attempts, DateTimeOffset start) => attempts
        .Where(a => a.Timestamp >= start)
        .GroupBy(a => a.BoulderId)
        .OrderByDescending(g => g.Max(a => a.Timestamp))
        .Select(g => new SessionLoggedBoulder(g.Key, g.First().Boulder.Name, g.First().Boulder.Grade, g.MaxBy(a => Rank(a.Type))!.Type, g.Count()))
        .ToList();

    private static int Rank(AttemptType type) => type switch
    {
        AttemptType.Flash => 2,
        AttemptType.Send => 1,
        _ => 0,
    };
}
